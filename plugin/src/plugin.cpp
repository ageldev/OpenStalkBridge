// OpenStalk Bridge - SCS SDK plugin for ETS2 / ATS
//
// One DLL that implements BOTH:
//   * a Telemetry SDK plugin  -> reads blinker / light / beacon / wiper / gear / retarder /
//                                cruise / nav speed limit and the current vehicle
//   * an Input SDK plugin     -> registers a "semantical" virtual input device whose inputs are
//                                game control names (lblinker, hblight, cruiectrlinc, ...)
// The desktop app talks to the plugin over the named pipe \\.\pipe\OpenStalkBridge.
//
// Protocol (text, one command per line, '\n' terminated)
//   app -> plugin : HELLO <ver> | HB | SET <input> <0|1> | PULSE <input> <count> | RELEASEALL
//   plugin -> app : HELLO <ver> plugin=<version> game=<id> inputs=<a,b,c>
//                   T k=v ...            (telemetry, ~20 Hz)
//                   V <id>\t<brand>\t<name> (current vehicle, when it changes)
//                   LOG <text>
//   Inputs after "[extra]" in openstalk_inputs.txt form a second device, so an unknown
//   name there cannot stop the main stalk device from registering.
//
// Safety: every held/queued virtual input is released when the pipe breaks or no line arrives
// from the app for HEARTBEAT_TIMEOUT_MS.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>

#include <atomic>
#include <chrono>
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <deque>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include "scssdk_telemetry.h"
#include "scssdk_input.h"
#include "eurotrucks2/scssdk_eut2.h"
#include "eurotrucks2/scssdk_telemetry_eut2.h"
#include "amtrucks/scssdk_ats.h"
#include "amtrucks/scssdk_telemetry_ats.h"
#include "common/scssdk_telemetry_common_channels.h"
#include "common/scssdk_telemetry_common_configs.h"
#include "common/scssdk_telemetry_truck_common_channels.h"

namespace {

#ifdef OSB_VERSION
constexpr const char* PLUGIN_VERSION = OSB_VERSION;   // set by build.ps1 from the app version
#else
constexpr const char* PLUGIN_VERSION = "1.7.0";
#endif
constexpr const wchar_t* PIPE_NAME = L"\\\\.\\pipe\\OpenStalkBridge";
constexpr int HEARTBEAT_TIMEOUT_MS = 1500;
constexpr int TELEMETRY_PERIOD_MS = 50;
constexpr int PULSE_ON_FRAMES = 3;   // frames an input stays pressed for one PULSE (at least)
constexpr int PULSE_GAP_FRAMES = 3;  // frames released between two queued pulses (at least)
// ...and at least this long in milliseconds: at 300+ fps three frames are only ~10 ms, which some
// controls (gear selector, parking brake) ignore.
constexpr unsigned long long PULSE_ON_MS = 70;
constexpr unsigned long long PULSE_GAP_MS = 50;
constexpr int MAX_QUEUED_PULSES = 20;

using clock_type = std::chrono::steady_clock;

// --------------------------------------------------------------------------------------------
// Shared state
// --------------------------------------------------------------------------------------------

struct InputSlot {
    std::string name;
    std::string display;
    bool held = false;       // SET state requested by the app
    int pulsesPending = 0;   // queued PULSEs
    bool pulseOn = false;    // currently inside a pulse
    int phaseFrames = 0;     // frames left in current pulse-on / gap phase
    unsigned long long phaseUntil = 0;  // GetTickCount64() time the current phase lasts at least until
    bool reported = false;   // last value reported to the game
};

struct Telemetry {
    float speed = 0.0f;         // m/s
    float cruise = 0.0f;        // m/s, 0 = cruise off
    float navLimit = 0.0f;      // m/s, 0 = unknown
    bool parkingBrake = false;
    bool lblinker = false;      // switch state
    bool rblinker = false;
    bool lblinkerLight = false; // lamp state (blinking)
    bool rblinkerLight = false;
    bool hazard = false;
    bool lightParking = false;
    bool lightLow = false;
    bool lightHigh = false;
    bool beacon = false;
    bool wipers = false;
    bool engine = false;
    int gear = 0;               // displayed gear, <0 reverse, 0 neutral
    int retarder = 0;           // current retarder level
    bool motorBrake = false;    // engine brake on (the game does not tell its strength)
};

std::mutex g_mx;                          // protects everything below
std::vector<InputSlot> g_slots;
size_t g_mainCount = 0;                   // slots [0, g_mainCount) = main device, rest = extra device
std::vector<scs_input_device_input_t> g_inputDefs;
Telemetry g_tele;                         // written by game-thread callbacks
Telemetry g_teleSnapshot;                 // copied at frame end, read by pipe thread
bool g_paused = true;
unsigned g_frames = 0;                    // frames the game has reported: the app sees from it whether the values are live
std::string g_gameId = "unknown";
std::string g_vehicleId, g_vehicleBrand, g_vehicleName;  // from the "truck" configuration event
unsigned g_vehicleSeq = 0;
std::string g_shifterType;      // "arcade", "automatic", "manual" (sequential) or "hshifter" - from the controls config
unsigned g_shifterSeq = 0;
std::deque<std::pair<int, std::string>> g_gameLogQueue; // flushed on the game thread
std::deque<std::string> g_appLogQueue;                  // forwarded to the app

scs_log_t g_gameLog = nullptr;

std::atomic<int> g_initCount{0};
std::atomic<bool> g_running{false};
std::thread g_pipeThread;
std::mutex g_threadMx;

// --------------------------------------------------------------------------------------------
// Logging (game log may only be called from the game thread -> queue it)
// --------------------------------------------------------------------------------------------

void log_msg(int type, const char* fmt, ...) {
    char buf[1024];
    va_list ap;
    va_start(ap, fmt);
    std::vsnprintf(buf, sizeof(buf), fmt, ap);
    va_end(ap);
    std::lock_guard<std::mutex> lk(g_mx);
    if (g_gameLogQueue.size() < 200) g_gameLogQueue.emplace_back(type, std::string("[OpenStalk] ") + buf);
    if (g_appLogQueue.size() < 200) g_appLogQueue.emplace_back(buf);
}

// Must be called on the game thread WITHOUT g_mx held.
void flush_game_log() {
    std::deque<std::pair<int, std::string>> q;
    {
        std::lock_guard<std::mutex> lk(g_mx);
        q.swap(g_gameLogQueue);
    }
    if (!g_gameLog) return;
    for (auto& e : q) g_gameLog(static_cast<scs_log_type_t>(e.first), e.second.c_str());
}

// --------------------------------------------------------------------------------------------
// Input slots
// --------------------------------------------------------------------------------------------

// g_mx must be held
int find_slot(const std::string& name) {
    for (size_t i = 0; i < g_slots.size(); ++i)
        if (g_slots[i].name == name) return static_cast<int>(i);
    return -1;
}

// g_mx must be held
void release_all_locked() {
    for (auto& s : g_slots) {
        s.held = false;
        s.pulsesPending = 0;
        s.pulseOn = false;
        s.phaseFrames = 0;
    }
}

void release_all() {
    std::lock_guard<std::mutex> lk(g_mx);
    release_all_locked();
}

// g_mx must be held; advances pulse state machines by one frame
void step_frame_locked(size_t begin, size_t end) {
    const unsigned long long now = GetTickCount64();
    for (size_t i = begin; i < end && i < g_slots.size(); ++i) {
        InputSlot& s = g_slots[i];
        if (s.phaseFrames > 0) --s.phaseFrames;
        const bool phaseDone = s.phaseFrames <= 0 && now >= s.phaseUntil;
        if (s.pulseOn) {
            if (phaseDone) {
                s.pulseOn = false;
                s.phaseFrames = PULSE_GAP_FRAMES;
                s.phaseUntil = now + PULSE_GAP_MS;
            }
        } else if (phaseDone && s.pulsesPending > 0) {
            --s.pulsesPending;
            s.pulseOn = true;
            s.phaseFrames = PULSE_ON_FRAMES;
            s.phaseUntil = now + PULSE_ON_MS;
        }
    }
}

std::wstring module_dir() {
    HMODULE self = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                       reinterpret_cast<LPCWSTR>(&module_dir), &self);
    wchar_t path[MAX_PATH * 2] = {};
    GetModuleFileNameW(self, path, static_cast<DWORD>(sizeof(path) / sizeof(path[0])));
    std::wstring p(path);
    const size_t pos = p.find_last_of(L"\\/");
    return pos == std::wstring::npos ? std::wstring() : p.substr(0, pos + 1);
}

std::string trim(const std::string& s) {
    const char* ws = " \t\r\n";
    const size_t b = s.find_first_not_of(ws);
    if (b == std::string::npos) return std::string();
    const size_t e = s.find_last_not_of(ws);
    return s.substr(b, e - b + 1);
}

// Default semantic inputs. They are game control names (as in controls.sii "mix <name>").
// Override by placing openstalk_inputs.txt next to the DLL.
const char* const DEFAULT_INPUTS[][2] = {
    {"lblinker", "Left blinker"},
    {"rblinker", "Right blinker"},
    {"light", "Light modes"},
    {"hblight", "High beam headlights"},
    {"lighthorn", "Headlight flash"},
    {"flasher4way", "Hazard warning"},
    {"horn", "Horn"},
    {"airhorn", "Air horn"},
    {"wipers", "Wipers"},
    {"wipersback", "Wipers back"},
    {"cruiectrl", "Cruise control"},
    {"cruiectrlinc", "Cruise control +"},
    {"cruiectrldec", "Cruise control -"},
    {"cruiectrlres", "Cruise control resume"},
    {"parkingbrake", "Parking brake"},
    {"gearup", "Shift up"},
    {"geardown", "Shift down"},
};
// Registered as a second device, so an unknown name here cannot break the main stalk device.
// Direct-state controls (exact light mode, gear, wiper position, retarder stage, held blinkers) live here.
const char* const DEFAULT_EXTRA[][2] = {
    {"retarderup", "Retarder +"},
    {"retarderdown", "Retarder -"},
    {"beacon", "Beacon"},
    {"lblinkerh", "Left blinker held"},
    {"rblinkerh", "Right blinker held"},
    {"lightoff", "Lights off"},
    {"lightpark", "Parking lights"},
    {"lighton", "Low beam"},
    {"gear0", "Neutral"},
    {"drive", "Drive"},
    {"reverse", "Reverse"},
    {"wipers0", "Wipers position 0"},
    {"wipers1", "Wipers position 1"},
    {"wipers2", "Wipers position 2"},
    {"wipers3", "Wipers position 3"},
    {"wipers4", "Wipers position 4"},
    {"retarder0", "Retarder stage 0"},
    {"retarder1", "Retarder stage 1"},
    {"retarder2", "Retarder stage 2"},
    {"retarder3", "Retarder stage 3"},
    {"retarder4", "Retarder stage 4"},
    {"retarder5", "Retarder stage 5"},
    {"engbrakeup", "Engine brake +"},
    {"engbrakedwn", "Engine brake -"},
    {"engbraketog", "Engine brake toggle"},
};

// The SDK only accepts these characters:
//   device/input names:          a-z 0-9 _
//   device/input display names:  A-Z a-z 0-9 _ space .
// Anything else makes register_device fail, so clean every string before handing it to the game.
std::string sdk_name(const std::string& in) {
    std::string r;
    for (char c : in) {
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
        if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_') r += c;
    }
    return r;
}

std::string sdk_display(const std::string& in) {
    std::string r;
    for (char c : in) {
        if (c == '+') { r += " plus"; continue; }
        if (c == '-') { r += " minus"; continue; }
        if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == ' ' || c == '.') r += c;
        else r += ' ';
    }
    // collapse double spaces and trim
    std::string out;
    for (char c : r) if (!(c == ' ' && (out.empty() || out.back() == ' '))) out += c;
    while (!out.empty() && out.back() == ' ') out.pop_back();
    return out.empty() ? std::string("Input") : out;
}

void load_inputs() {
    std::vector<std::pair<std::string, std::string>> main, extra;
    bool fileFound = false;
    const std::wstring file = module_dir() + L"openstalk_inputs.txt";
    FILE* f = nullptr;
    if (_wfopen_s(&f, file.c_str(), L"rb") == 0 && f) {
        fileFound = true;
        bool inExtra = false;
        char line[512];
        while (std::fgets(line, sizeof(line), f)) {
            std::string l = trim(line);
            if (l.empty() || l[0] == '#' || l[0] == ';') continue;
            if (l == "[extra]") { inExtra = true; continue; }
            if (l == "[main]") { inExtra = false; continue; }
            std::string name = l, display = l;
            const size_t bar = l.find('|');
            if (bar != std::string::npos) {
                name = trim(l.substr(0, bar));
                display = trim(l.substr(bar + 1));
            }
            if (name.empty() || name.find(' ') != std::string::npos) continue;
            if (sdk_name(name) != name) {
                log_msg(SCS_LOG_TYPE_warning, "Skipping '%s': control names may only use a-z, 0-9 and _", name.c_str());
                continue;
            }
            (inExtra ? extra : main).emplace_back(name, display);
        }
        std::fclose(f);
        log_msg(SCS_LOG_TYPE_message, "openstalk_inputs.txt: %u main + %u extra inputs",
                static_cast<unsigned>(main.size()), static_cast<unsigned>(extra.size()));
    }
    if (main.empty()) {
        for (const auto& d : DEFAULT_INPUTS) main.emplace_back(d[0], d[1]);
        log_msg(SCS_LOG_TYPE_message, "Using %u built-in default inputs", static_cast<unsigned>(main.size()));
    }
    if (!fileFound)
        for (const auto& d : DEFAULT_EXTRA) extra.emplace_back(d[0], d[1]);

    std::lock_guard<std::mutex> lk(g_mx);
    g_slots.clear();
    for (auto* lst : {&main, &extra})
        for (auto& e : *lst) {
            InputSlot s;
            s.name = e.first;
            s.display = sdk_display(e.second);
            g_slots.push_back(std::move(s));
        }
    g_mainCount = main.size();
    // Build SDK descriptors; strings live in g_slots which is never resized after this point.
    g_inputDefs.clear();
    for (auto& s : g_slots) {
        scs_input_device_input_t d;
        std::memset(&d, 0, sizeof(d));
        d.name = s.name.c_str();
        d.display_name = s.display.c_str();
        d.value_type = SCS_VALUE_TYPE_bool;
        g_inputDefs.push_back(d);
    }
}

// --------------------------------------------------------------------------------------------
// Pipe server thread
// --------------------------------------------------------------------------------------------

bool pipe_write(HANDLE h, const std::string& s) {
    OVERLAPPED ov;
    std::memset(&ov, 0, sizeof(ov));
    ov.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!ov.hEvent) return false;
    DWORD written = 0;
    BOOL ok = WriteFile(h, s.data(), static_cast<DWORD>(s.size()), nullptr, &ov);
    if (!ok && GetLastError() == ERROR_IO_PENDING) {
        if (WaitForSingleObject(ov.hEvent, 500) != WAIT_OBJECT_0) {
            CancelIo(h);
            GetOverlappedResult(h, &ov, &written, TRUE);
            CloseHandle(ov.hEvent);
            return false;
        }
        ok = TRUE;
    }
    if (ok) ok = GetOverlappedResult(h, &ov, &written, FALSE);
    CloseHandle(ov.hEvent);
    return ok && written == s.size();
}

std::string build_telemetry_line() {
    Telemetry t;
    bool paused;
    unsigned frames;
    {
        std::lock_guard<std::mutex> lk(g_mx);
        t = g_teleSnapshot;
        paused = g_paused;
        frames = g_frames;
    }
    char buf[512];
    std::snprintf(buf, sizeof(buf),
                  "T sp=%.3f cc=%.3f lim=%.3f pb=%d lb=%d rb=%d llb=%d lrb=%d hz=%d lp=%d lo=%d hi=%d bc=%d wp=%d en=%d g=%d rt=%d mb=%d pa=%d fr=%u\n",
                  t.speed, t.cruise, t.navLimit, t.parkingBrake ? 1 : 0, t.lblinker ? 1 : 0, t.rblinker ? 1 : 0,
                  t.lblinkerLight ? 1 : 0, t.rblinkerLight ? 1 : 0, t.hazard ? 1 : 0, t.lightParking ? 1 : 0,
                  t.lightLow ? 1 : 0, t.lightHigh ? 1 : 0, t.beacon ? 1 : 0, t.wipers ? 1 : 0, t.engine ? 1 : 0, t.gear, t.retarder, t.motorBrake ? 1 : 0, paused ? 1 : 0, frames);
    return buf;
}

std::string build_hello_line() {
    std::lock_guard<std::mutex> lk(g_mx);
    std::string s = std::string("HELLO 1 plugin=") + PLUGIN_VERSION + " game=" + g_gameId + " inputs=";
    for (size_t i = 0; i < g_slots.size(); ++i) {
        if (i) s += ',';
        s += g_slots[i].name;
    }
    s += '\n';
    return s;
}

// Returns a reply line to send (may be empty).
std::string handle_command(const std::string& line) {
    char cmd[32] = {}, name[128] = {};
    int value = 0;
    const int n = std::sscanf(line.c_str(), "%31s %127s %d", cmd, name, &value);
    if (n < 1) return std::string();

    if (std::strcmp(cmd, "HB") == 0) return std::string();
    if (std::strcmp(cmd, "HELLO") == 0) return build_hello_line();
    if (std::strcmp(cmd, "RELEASEALL") == 0) {
        release_all();
        return std::string();
    }
    if (n >= 3 && (std::strcmp(cmd, "SET") == 0 || std::strcmp(cmd, "PULSE") == 0)) {
        std::lock_guard<std::mutex> lk(g_mx);
        const int idx = find_slot(name);
        if (idx < 0) {
            if (g_appLogQueue.size() < 200) g_appLogQueue.emplace_back(std::string("Unknown input '") + name + "' (not in openstalk_inputs.txt)");
            return std::string();
        }
        InputSlot& s = g_slots[static_cast<size_t>(idx)];
        if (cmd[0] == 'S') {
            s.held = value != 0;
        } else {
            s.pulsesPending += value > 0 ? value : 1;
            if (s.pulsesPending > MAX_QUEUED_PULSES) s.pulsesPending = MAX_QUEUED_PULSES;
        }
    }
    return std::string();
}

void serve_client(HANDLE h) {
    OVERLAPPED rov;
    std::memset(&rov, 0, sizeof(rov));
    rov.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!rov.hEvent) return;

    char buf[4096];
    std::string acc;
    bool readPending = false;
    auto lastRx = clock_type::now();
    auto lastTx = clock_type::now() - std::chrono::seconds(1);
    unsigned sentVehicleSeq = ~0u;
    unsigned sentShifterSeq = ~0u;

    log_msg(SCS_LOG_TYPE_message, "App connected");

    while (g_running.load()) {
        if (!readPending) {
            ResetEvent(rov.hEvent);
            const BOOL r = ReadFile(h, buf, sizeof(buf), nullptr, &rov);
            if (!r && GetLastError() != ERROR_IO_PENDING) break;
            readPending = true;
        }

        const DWORD w = WaitForSingleObject(rov.hEvent, 20);
        if (w == WAIT_OBJECT_0) {
            DWORD got = 0;
            if (!GetOverlappedResult(h, &rov, &got, FALSE)) {
                readPending = false;
                break;
            }
            readPending = false;
            lastRx = clock_type::now();
            acc.append(buf, got);
            if (acc.size() > 65536) acc.clear();
            size_t pos;
            bool fail = false;
            while ((pos = acc.find('\n')) != std::string::npos) {
                const std::string line = trim(acc.substr(0, pos));
                acc.erase(0, pos + 1);
                const std::string reply = handle_command(line);
                if (!reply.empty() && !pipe_write(h, reply)) {
                    fail = true;
                    break;
                }
            }
            if (fail) break;
        }

        const auto now = clock_type::now();
        if (now - lastRx > std::chrono::milliseconds(HEARTBEAT_TIMEOUT_MS)) {
            log_msg(SCS_LOG_TYPE_warning, "Heartbeat lost - releasing all inputs");
            break;
        }
        if (now - lastTx >= std::chrono::milliseconds(TELEMETRY_PERIOD_MS)) {
            lastTx = now;
            std::string out = build_telemetry_line();
            {
                std::lock_guard<std::mutex> lk(g_mx);
                if (sentShifterSeq != g_shifterSeq) {
                    sentShifterSeq = g_shifterSeq;
                    if (!g_shifterType.empty()) out += "C shifter=" + g_shifterType + "\n";
                }
                if (sentVehicleSeq != g_vehicleSeq) {
                    sentVehicleSeq = g_vehicleSeq;
                    out += "V " + g_vehicleId + "\t" + g_vehicleBrand + "\t" + g_vehicleName + "\n";
                }
                while (!g_appLogQueue.empty()) {
                    out += "LOG " + g_appLogQueue.front() + "\n";
                    g_appLogQueue.pop_front();
                }
            }
            if (!pipe_write(h, out)) break;
        }
    }

    if (readPending) {
        DWORD got = 0;
        CancelIo(h);
        GetOverlappedResult(h, &rov, &got, TRUE);
    }
    CloseHandle(rov.hEvent);
    release_all();
    log_msg(SCS_LOG_TYPE_message, "App disconnected - all inputs released");
}

void pipe_thread_main() {
    while (g_running.load()) {
        HANDLE h = CreateNamedPipeW(PIPE_NAME, PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED,
                                    PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS,
                                    1, 65536, 65536, 0, nullptr);
        if (h == INVALID_HANDLE_VALUE) {
            Sleep(1000);
            continue;
        }

        OVERLAPPED cov;
        std::memset(&cov, 0, sizeof(cov));
        cov.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        bool connected = false;
        if (cov.hEvent) {
            if (ConnectNamedPipe(h, &cov)) {
                connected = true;
            } else {
                const DWORD e = GetLastError();
                if (e == ERROR_PIPE_CONNECTED) {
                    connected = true;
                } else if (e == ERROR_IO_PENDING) {
                    while (g_running.load()) {
                        if (WaitForSingleObject(cov.hEvent, 200) == WAIT_OBJECT_0) {
                            DWORD dummy = 0;
                            connected = GetOverlappedResult(h, &cov, &dummy, FALSE) != 0;
                            break;
                        }
                    }
                    if (!connected) {
                        DWORD dummy = 0;
                        CancelIo(h);
                        GetOverlappedResult(h, &cov, &dummy, TRUE);
                    }
                }
            }
            CloseHandle(cov.hEvent);
        }

        if (connected && g_running.load()) serve_client(h);

        DisconnectNamedPipe(h);
        CloseHandle(h);
    }
    release_all();
}

void start_runtime() {
    std::lock_guard<std::mutex> lk(g_threadMx);
    if (g_initCount.fetch_add(1) == 0) {
        g_running = true;
        g_pipeThread = std::thread(pipe_thread_main);
    }
}

void stop_runtime() {
    std::lock_guard<std::mutex> lk(g_threadMx);
    if (g_initCount.fetch_sub(1) == 1) {
        g_running = false;
        if (g_pipeThread.joinable()) g_pipeThread.join();
        release_all();
    }
}

void set_game_id(const char* id) {
    std::lock_guard<std::mutex> lk(g_mx);
    if (id && std::strcmp(id, SCS_GAME_ID_EUT2) == 0) g_gameId = "eut2";
    else if (id && std::strcmp(id, SCS_GAME_ID_ATS) == 0) g_gameId = "ats";
    else g_gameId = id ? id : "unknown";
}

// --------------------------------------------------------------------------------------------
// Telemetry callbacks (game thread)
// --------------------------------------------------------------------------------------------

SCSAPI_VOID tele_store_bool(const scs_string_t, const scs_u32_t, const scs_value_t* const value, const scs_context_t ctx) {
    *static_cast<bool*>(ctx) = value && value->value_bool.value != 0;
}

SCSAPI_VOID tele_store_float(const scs_string_t, const scs_u32_t, const scs_value_t* const value, const scs_context_t ctx) {
    *static_cast<float*>(ctx) = value ? value->value_float.value : 0.0f;
}

SCSAPI_VOID tele_store_s32(const scs_string_t, const scs_u32_t, const scs_value_t* const value, const scs_context_t ctx) {
    *static_cast<int*>(ctx) = value ? static_cast<int>(value->value_s32.value) : 0;
}

SCSAPI_VOID tele_store_u32(const scs_string_t, const scs_u32_t, const scs_value_t* const value, const scs_context_t ctx) {
    *static_cast<int*>(ctx) = value ? static_cast<int>(value->value_u32.value) : 0;
}

SCSAPI_VOID tele_frame_end(const scs_event_t, const void* const, const scs_context_t) {
    {
        std::lock_guard<std::mutex> lk(g_mx);
        g_teleSnapshot = g_tele;
        ++g_frames;
    }
    flush_game_log();
}

// strips characters that would break the line protocol
std::string clean(const char* s) {
    std::string r = s ? s : "";
    for (char& c : r)
        if (c == '\n' || c == '\r' || c == '\t') c = ' ';
    return r;
}

SCSAPI_VOID tele_config(const scs_event_t, const void* const event_info, const scs_context_t) {
    const auto* cfg = static_cast<const scs_telemetry_configuration_t*>(event_info);
    if (!cfg || !cfg->id) return;
    if (std::strcmp(cfg->id, "controls") == 0) {   // SCS_TELEMETRY_CONFIG_controls
        for (const scs_named_value_t* a = cfg->attributes; a && a->name; ++a) {
            if (a->value.type == SCS_VALUE_TYPE_string && std::strcmp(a->name, "shifter.type") == 0) {
                std::lock_guard<std::mutex> lk(g_mx);
                g_shifterType = clean(a->value.value_string.value);
                ++g_shifterSeq;
            }
        }
        return;
    }
    if (std::strcmp(cfg->id, SCS_TELEMETRY_CONFIG_truck) != 0) return;
    std::string id, brand, name;
    for (const scs_named_value_t* a = cfg->attributes; a && a->name; ++a) {
        if (a->value.type != SCS_VALUE_TYPE_string) continue;
        if (std::strcmp(a->name, SCS_TELEMETRY_CONFIG_ATTRIBUTE_id) == 0) id = clean(a->value.value_string.value);
        else if (std::strcmp(a->name, SCS_TELEMETRY_CONFIG_ATTRIBUTE_brand) == 0) brand = clean(a->value.value_string.value);
        else if (std::strcmp(a->name, SCS_TELEMETRY_CONFIG_ATTRIBUTE_name) == 0) name = clean(a->value.value_string.value);
    }
    std::lock_guard<std::mutex> lk(g_mx);
    g_vehicleId = id;
    g_vehicleBrand = brand;
    g_vehicleName = name;
    ++g_vehicleSeq;
}

SCSAPI_VOID tele_paused(const scs_event_t event, const void* const, const scs_context_t) {
    std::lock_guard<std::mutex> lk(g_mx);
    g_paused = (event == SCS_TELEMETRY_EVENT_paused);
}

// --------------------------------------------------------------------------------------------
// Input callback (game thread)
// --------------------------------------------------------------------------------------------

// Every registered device covers a range of g_slots; the device's context points to its range.
// input_index is relative to that range.
struct DevRange { size_t begin; size_t end; };
std::deque<DevRange> g_devRanges;   // deque: pointers stay valid while it grows

SCSAPI_RESULT input_event_cb(scs_input_event_t* const event_info, const scs_u32_t flags, const scs_context_t context) {
    const DevRange* r = static_cast<const DevRange*>(context);
    if (!r) return SCS_RESULT_not_found;
    if (flags & SCS_INPUT_EVENT_CALLBACK_FLAG_first_in_frame) {
        if (r->begin == 0) flush_game_log();
        std::lock_guard<std::mutex> lk(g_mx);
        step_frame_locked(r->begin, r->end);
    }
    std::lock_guard<std::mutex> lk(g_mx);
    for (size_t i = r->begin; i < r->end && i < g_slots.size(); ++i) {
        InputSlot& s = g_slots[i];
        const bool desired = s.held || s.pulseOn;
        if (desired != s.reported) {
            s.reported = desired;
            event_info->input_index = static_cast<scs_u32_t>(i - r->begin);
            event_info->value_bool.value = desired ? 1 : 0;
            return SCS_RESULT_ok;
        }
    }
    return SCS_RESULT_not_found;
}

// Registers inputs [begin, end) as one device. If the game rejects it (usually one unknown
// control name), every input is registered as its own device so one bad name only disables itself.
// Returns the number of inputs the game accepted.
size_t register_range(const scs_input_init_params_v100_t* p, size_t begin, size_t end, const char* name, const char* display) {
    if (begin >= end) return 0;
    static std::deque<std::string> names;   // device name/display strings must outlive registration
    g_devRanges.push_back({begin, end});
    scs_input_device_t dev;
    std::memset(&dev, 0, sizeof(dev));
    dev.name = name;
    dev.display_name = display;
    dev.type = SCS_INPUT_DEVICE_TYPE_semantical;
    dev.input_count = static_cast<scs_u32_t>(end - begin);
    dev.inputs = g_inputDefs.data() + begin;
    dev.input_event_callback = input_event_cb;
    dev.callback_context = &g_devRanges.back();
    if (p->register_device(&dev) == SCS_RESULT_ok) return end - begin;
    g_devRanges.pop_back();

    log_msg(SCS_LOG_TYPE_warning, "Game rejected device '%s' - registering its controls one by one", name);
    size_t ok = 0;
    std::string rejected;
    for (size_t i = begin; i < end; ++i) {
        names.push_back(sdk_name(std::string(name) + "_" + g_inputDefs[i].name));
        const char* dn = names.back().c_str();
        names.push_back(sdk_display(std::string(display) + " " + g_inputDefs[i].display_name));
        const char* dd = names.back().c_str();
        g_devRanges.push_back({i, i + 1});
        scs_input_device_t one;
        std::memset(&one, 0, sizeof(one));
        one.name = dn;
        one.display_name = dd;
        one.type = SCS_INPUT_DEVICE_TYPE_semantical;
        one.input_count = 1;
        one.inputs = g_inputDefs.data() + i;
        one.input_event_callback = input_event_cb;
        one.callback_context = &g_devRanges.back();
        if (p->register_device(&one) == SCS_RESULT_ok) ++ok;
        else {
            g_devRanges.pop_back();
            if (!rejected.empty()) rejected += ", ";
            rejected += g_inputDefs[i].name;
        }
    }
    if (!rejected.empty())
        log_msg(SCS_LOG_TYPE_error, "Unknown game control name(s): %s - fix them in openstalk_inputs.txt", rejected.c_str());
    return ok;
}

}  // namespace

// --------------------------------------------------------------------------------------------
// Exported entry points (renamed to scs_* via openstalk_plugin.def)
// --------------------------------------------------------------------------------------------

extern "C" {

SCSAPI_RESULT osb_telemetry_init(const scs_u32_t version, const scs_telemetry_init_params_t* const params) {
    if (version != SCS_TELEMETRY_VERSION_1_01) return SCS_RESULT_unsupported;
    const auto* p = static_cast<const scs_telemetry_init_params_v101_t*>(params);
    if (!g_gameLog) g_gameLog = p->common.log;
    set_game_id(p->common.game_id);

    bool ok = true;
    ok &= p->register_for_event(SCS_TELEMETRY_EVENT_frame_end, tele_frame_end, nullptr) == SCS_RESULT_ok;
    ok &= p->register_for_event(SCS_TELEMETRY_EVENT_paused, tele_paused, nullptr) == SCS_RESULT_ok;
    ok &= p->register_for_event(SCS_TELEMETRY_EVENT_started, tele_paused, nullptr) == SCS_RESULT_ok;
    p->register_for_event(SCS_TELEMETRY_EVENT_configuration, tele_config, nullptr);  // optional: vehicle name
    if (!ok) {
        if (g_gameLog) g_gameLog(SCS_LOG_TYPE_error, "[OpenStalk] Unable to register telemetry events");
        return SCS_RESULT_generic_error;
    }

    const scs_u32_t nv = SCS_TELEMETRY_CHANNEL_FLAG_no_value;
    struct Reg { const char* name; scs_value_type_t type; void* target; };
    const Reg regs[] = {
        {SCS_TELEMETRY_TRUCK_CHANNEL_speed, SCS_VALUE_TYPE_float, &g_tele.speed},
        {SCS_TELEMETRY_TRUCK_CHANNEL_cruise_control, SCS_VALUE_TYPE_float, &g_tele.cruise},
        {SCS_TELEMETRY_TRUCK_CHANNEL_navigation_speed_limit, SCS_VALUE_TYPE_float, &g_tele.navLimit},
        {SCS_TELEMETRY_TRUCK_CHANNEL_parking_brake, SCS_VALUE_TYPE_bool, &g_tele.parkingBrake},
        {SCS_TELEMETRY_TRUCK_CHANNEL_lblinker, SCS_VALUE_TYPE_bool, &g_tele.lblinker},
        {SCS_TELEMETRY_TRUCK_CHANNEL_rblinker, SCS_VALUE_TYPE_bool, &g_tele.rblinker},
        {SCS_TELEMETRY_TRUCK_CHANNEL_light_lblinker, SCS_VALUE_TYPE_bool, &g_tele.lblinkerLight},
        {SCS_TELEMETRY_TRUCK_CHANNEL_light_rblinker, SCS_VALUE_TYPE_bool, &g_tele.rblinkerLight},
#ifdef SCS_TELEMETRY_TRUCK_CHANNEL_hazard_warning
        {SCS_TELEMETRY_TRUCK_CHANNEL_hazard_warning, SCS_VALUE_TYPE_bool, &g_tele.hazard},
#endif
        {SCS_TELEMETRY_TRUCK_CHANNEL_light_parking, SCS_VALUE_TYPE_bool, &g_tele.lightParking},
        {SCS_TELEMETRY_TRUCK_CHANNEL_light_low_beam, SCS_VALUE_TYPE_bool, &g_tele.lightLow},
        {SCS_TELEMETRY_TRUCK_CHANNEL_light_high_beam, SCS_VALUE_TYPE_bool, &g_tele.lightHigh},
#ifdef SCS_TELEMETRY_TRUCK_CHANNEL_light_beacon
        {SCS_TELEMETRY_TRUCK_CHANNEL_light_beacon, SCS_VALUE_TYPE_bool, &g_tele.beacon},
#endif
        {SCS_TELEMETRY_TRUCK_CHANNEL_wipers, SCS_VALUE_TYPE_bool, &g_tele.wipers},
        {SCS_TELEMETRY_TRUCK_CHANNEL_engine_enabled, SCS_VALUE_TYPE_bool, &g_tele.engine},
        {SCS_TELEMETRY_TRUCK_CHANNEL_displayed_gear, SCS_VALUE_TYPE_s32, &g_tele.gear},
#ifdef SCS_TELEMETRY_TRUCK_CHANNEL_retarder_level
        {SCS_TELEMETRY_TRUCK_CHANNEL_retarder_level, SCS_VALUE_TYPE_u32, &g_tele.retarder},
#endif
#ifdef SCS_TELEMETRY_TRUCK_CHANNEL_motor_brake
        {SCS_TELEMETRY_TRUCK_CHANNEL_motor_brake, SCS_VALUE_TYPE_bool, &g_tele.motorBrake},
#endif
    };
    for (const Reg& r : regs) {
        scs_telemetry_channel_callback_t cb =
            r.type == SCS_VALUE_TYPE_bool ? tele_store_bool
            : r.type == SCS_VALUE_TYPE_float ? tele_store_float
            : r.type == SCS_VALUE_TYPE_u32 ? tele_store_u32 : tele_store_s32;
        if (p->register_for_channel(r.name, SCS_U32_NIL, r.type, nv, cb, r.target) != SCS_RESULT_ok) {
            if (g_gameLog) {
                std::string m = std::string("[OpenStalk] Channel not available: ") + r.name;
                g_gameLog(SCS_LOG_TYPE_warning, m.c_str());
            }
        }
    }

    start_runtime();
    if (g_gameLog) g_gameLog(SCS_LOG_TYPE_message, "[OpenStalk] Telemetry initialized");
    return SCS_RESULT_ok;
}

SCSAPI_VOID osb_telemetry_shutdown(void) {
    stop_runtime();
}

SCSAPI_RESULT osb_input_init(const scs_u32_t version, const scs_input_init_params_t* const params) {
    if (version != SCS_INPUT_VERSION_1_00) return SCS_RESULT_unsupported;
    const auto* p = static_cast<const scs_input_init_params_v100_t*>(params);
    if (!g_gameLog) g_gameLog = p->common.log;
    set_game_id(p->common.game_id);

    load_inputs();
    flush_game_log();
    g_devRanges.clear();

    size_t mainCount, total;
    {
        std::lock_guard<std::mutex> lk(g_mx);
        mainCount = g_mainCount;
        total = g_inputDefs.size();
    }

    const size_t okMain = register_range(p, 0, mainCount, "openstalk", "OpenStalk Bridge");
    const size_t okExtra = register_range(p, mainCount, total, "openstalk_extra", "OpenStalk Bridge extra");
    log_msg(SCS_LOG_TYPE_message, "Game accepted %u of %u controls",
            static_cast<unsigned>(okMain + okExtra), static_cast<unsigned>(total));
    flush_game_log();
    if (okMain + okExtra == 0) return SCS_RESULT_generic_error;

    start_runtime();
    if (p->common.log) p->common.log(SCS_LOG_TYPE_message, "[OpenStalk] Input devices registered");
    return SCS_RESULT_ok;
}

SCSAPI_VOID osb_input_shutdown(void) {
    stop_runtime();
}

}  // extern "C"
