// OpenStalk Bridge plugin for OMSI 2 (and openOMSI, which loads OMSI 2 plugin DLLs on Windows).
//
// OMSI loads plugins\openstalk_omsi.dll because of plugins\openstalk_omsi.opl and calls, every frame:
//   AccessVariable(i, &value, &write)  for each [varlist] entry: read it, or set write = true to change it
//   AccessTrigger(i, &active)          for each [triggers] entry: active = true runs that trigger once
// The standard triggers are the ones OMSI's keyboard settings use (keyboard.cfg), so they work on nearly every bus.
// all stdcall, 32-bit (OMSI 2 is a 32-bit program).
//
// To the app (UDP on 127.0.0.1, like the BeamNG mod):
//   state, every 50 ms, to port 4447:  OSBO1;name=value;name=value;...
//   commands, on port 4448:            T:<trigger>        run a trigger once
//                                      H:<trigger>:1|0    hold a trigger (horn) / let it go
//                                      (the game itself runs <trigger>_off when a trigger is let go)
//                                      V:<var>=<value>    write a variable
// Everything also goes to plugins\openstalk_omsi.log, so the first versions can be checked from the log alone.

#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <atomic>
#include <cstdarg>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <thread>
#include <vector>
#include "vars.h"

#ifndef OSB_VERSION
#define OSB_VERSION "dev"
#endif

namespace {

constexpr unsigned short kStatePort = 4447;
constexpr unsigned short kCommandPort = 4448;

std::mutex g_lock;
// Variables and triggers come from the lists in openstalk_omsi.opl (OMSI numbers them in that order), so the app can add
// the names the installed buses use. vars.h holds the built-in lists, used when the file cannot be read.
std::vector<std::string> g_var;
std::vector<float> g_vals, g_logged, g_writeVal;
std::vector<char> g_writeWant;
// when OMSI last asked for each variable: it only asks for the ones the bus has, so the app is told only about those
std::vector<DWORD> g_seenAt;
int g_velocity = -1, g_volt = -1, g_blinkL = -1, g_blinkR = -1;   // change all the time: not logged
// the bus's name, as openOMSI tells it (OMSI 2 has no such variables and skips them): 0 manufacturer, 1 model
std::string g_bus[2];
DWORD g_busAt[2] = {};
std::vector<std::string> g_trig;
std::vector<int> g_fire;          // presses still to do: one frame true, then one frame false each
std::vector<char> g_down;         // what the game was told in the last frame
std::vector<char> g_hold;
long g_frames = 0;

std::atomic<bool> g_run{false};
std::thread g_net;
SOCKET g_sock = INVALID_SOCKET;
FILE* g_log = nullptr;
std::string g_dir;

void Log(const char* fmt, ...)
{
    if (!g_log) return;
    SYSTEMTIME t; GetLocalTime(&t);
    std::fprintf(g_log, "%02d:%02d:%02d.%03d  ", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds);
    va_list a; va_start(a, fmt); std::vfprintf(g_log, fmt, a); va_end(a);
    std::fputc('\n', g_log);
    std::fflush(g_log);
}

int TrigIndex(const char* name)
{
    for (size_t i = 0; i < g_trig.size(); i++) if (_stricmp(g_trig[i].c_str(), name) == 0) return static_cast<int>(i);
    return -1;
}

int VarIndex(const char* name)
{
    for (size_t i = 0; i < g_var.size(); i++) if (_stricmp(g_var[i].c_str(), name) == 0) return static_cast<int>(i);
    return -1;
}

void Command(char* s)
{
    size_t n = std::strlen(s);
    while (n && (s[n - 1] == '\r' || s[n - 1] == '\n' || s[n - 1] == ' ')) s[--n] = 0;
    if (n < 3 || s[1] != ':') { Log("? command '%s'", s); return; }
    char* arg = s + 2;
    std::lock_guard<std::mutex> g(g_lock);
    if (s[0] == 'T') {
        int i = TrigIndex(arg);
        if (i < 0) { Log("unknown trigger '%s'", arg); return; }
        if (g_fire[i] < 20) g_fire[i]++;
        Log("run trigger %s", g_trig[i].c_str());
    } else if (s[0] == 'H') {
        char* c = std::strrchr(arg, ':');
        if (!c) return;
        *c = 0;
        bool on = c[1] == '1';
        int i = TrigIndex(arg);
        if (i < 0) { Log("unknown trigger '%s'", arg); return; }
        if ((g_hold[i] != 0) == on) return;
        g_hold[i] = on ? 1 : 0;
        Log("hold %s %s", g_trig[i].c_str(), on ? "on" : "off");
    } else if (s[0] == 'V') {
        char* e = std::strchr(arg, '=');
        if (!e) return;
        *e = 0;
        int i = VarIndex(arg);
        if (i < 0) { Log("unknown variable '%s'", arg); return; }
        g_writeVal[i] = static_cast<float>(std::atof(e + 1));
        g_writeWant[i] = 1;
        Log("write %s = %g", g_var[i].c_str(), g_writeVal[i]);
    }
}

void NetLoop()
{
    sockaddr_in to{};
    to.sin_family = AF_INET;
    to.sin_port = htons(kStatePort);
    inet_pton(AF_INET, "127.0.0.1", &to.sin_addr);
    char buf[512];
    DWORD lastSend = 0;
    while (g_run) {
        fd_set rd; FD_ZERO(&rd); FD_SET(g_sock, &rd);
        timeval tv{0, 20000};
        if (select(0, &rd, nullptr, nullptr, &tv) > 0) {
            int r = recv(g_sock, buf, sizeof(buf) - 1, 0);
            if (r > 0) { buf[r] = 0; Command(buf); }
        }
        DWORD now = GetTickCount();
        if (now - lastSend >= 50) {
            lastSend = now;
            std::string msg = "OSBO1";
            char v[64];
            {
                std::lock_guard<std::mutex> g(g_lock);
                std::snprintf(v, sizeof(v), ";frames=%ld", g_frames);
                msg += v;
                static const char* const kBus[2] = {"@maker", "@model"};
                for (int i = 0; i < 2; i++)
                    if (!g_bus[i].empty() && static_cast<int>(now - g_busAt[i]) <= 2000) { msg += ";"; msg += kBus[i]; msg += "="; msg += g_bus[i]; }
                for (size_t i = 0; i < g_var.size(); i++) {
                    // signed: the game may have asked for it a moment after "now" was read
                    if (!g_seenAt[i] || static_cast<int>(now - g_seenAt[i]) > 2000) continue;   // not on this bus
                    std::snprintf(v, sizeof(v), "=%g", g_vals[i]);
                    msg += ";"; msg += g_var[i];
                    msg += v;
                }
            }
            sendto(g_sock, msg.c_str(), static_cast<int>(msg.size()), 0, reinterpret_cast<sockaddr*>(&to), sizeof(to));
        }
    }
}

// One list of the .opl: "[section]", a count, then that many names.
std::vector<std::string> ReadList(const char* section)
{
    std::vector<std::string> out;
    if (FILE* f = std::fopen((g_dir + "openstalk_omsi.opl").c_str(), "r")) {
        char line[256];
        int state = 0, left = 0;           // 0 looking for the section, 1 count next, 2 names
        while (std::fgets(line, sizeof(line), f)) {
            size_t n = std::strlen(line);
            while (n && (line[n - 1] == '\r' || line[n - 1] == '\n' || line[n - 1] == ' ' || line[n - 1] == '\t')) line[--n] = 0;
            if (state == 0) { if (_stricmp(line, section) == 0) state = 1; }
            else if (state == 1) { if (n) { left = std::atoi(line); state = 2; } }
            else if (left > 0) { out.emplace_back(line); left--; }
            else break;
        }
        std::fclose(f);
    }
    return out;
}

void LoadLists()
{
    g_trig = ReadList("[triggers]");
    if (g_trig.empty()) {
        Log("could not read the trigger list from openstalk_omsi.opl, using the built-in one");
        for (int i = 0; i < kTrigCount; i++) g_trig.emplace_back(kTriggers[i]);
    }
    g_var = ReadList("[varlist]");
    if (g_var.empty()) {
        Log("could not read the variable list from openstalk_omsi.opl, using the built-in one");
        for (int i = 0; i < kVarCount; i++) g_var.emplace_back(kVars[i]);
    }
    g_fire.assign(g_trig.size(), 0);
    g_hold.assign(g_trig.size(), 0);
    g_down.assign(g_trig.size(), 0);
    g_vals.assign(g_var.size(), 0.f);
    g_logged.assign(g_var.size(), NAN);
    g_writeVal.assign(g_var.size(), 0.f);
    g_writeWant.assign(g_var.size(), 0);
    g_seenAt.assign(g_var.size(), 0);
    g_velocity = VarIndex("Velocity"); g_volt = VarIndex("elec_busbar_main");
    g_blinkL = VarIndex("lights_blinker_l"); g_blinkR = VarIndex("lights_blinker_r");
}

} // namespace

extern "C" {

void __stdcall PluginStart(void* /*owner*/)
{
    char path[MAX_PATH] = {};
    HMODULE self = nullptr;
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                       reinterpret_cast<LPCSTR>(&PluginStart), &self);
    GetModuleFileNameA(self, path, MAX_PATH);
    g_dir = path;
    g_dir = g_dir.substr(0, g_dir.find_last_of("\\/") + 1);
    g_log = std::fopen((g_dir + "openstalk_omsi.log").c_str(), "w");
    LoadLists();
    Log("OpenStalk Bridge OMSI plugin %s started (%d variables, %d triggers)", OSB_VERSION, static_cast<int>(g_var.size()), static_cast<int>(g_trig.size()));

    WSADATA w;
    if (WSAStartup(MAKEWORD(2, 2), &w) != 0) { Log("WSAStartup failed"); return; }
    g_sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    sockaddr_in me{};
    me.sin_family = AF_INET;
    me.sin_port = htons(kCommandPort);
    inet_pton(AF_INET, "127.0.0.1", &me.sin_addr);
    if (g_sock == INVALID_SOCKET || bind(g_sock, reinterpret_cast<sockaddr*>(&me), sizeof(me)) != 0) {
        Log("cannot open UDP port %d (error %d)", kCommandPort, WSAGetLastError());
        return;
    }
    g_run = true;
    g_net = std::thread(NetLoop);
    Log("listening for commands on 127.0.0.1:%d, state to port %d", kCommandPort, kStatePort);
}

void __stdcall PluginFinalize()
{
    g_run = false;
    if (g_net.joinable()) g_net.join();
    if (g_sock != INVALID_SOCKET) closesocket(g_sock);
    WSACleanup();
    Log("stopped");
    if (g_log) std::fclose(g_log);
    g_log = nullptr;
}

void __stdcall AccessVariable(unsigned short i, float* value, bool* write)
{
    std::lock_guard<std::mutex> g(g_lock);
    if (i >= g_var.size() || !value) return;
    // OMSI calls this only for the variables the bus has: the first one in the list (lights_sw_blinker) is missing
    // on some buses, and the app then thought no bus was driven. Any call means OMSI is running a bus.
    g_frames++;
    g_seenAt[i] = GetTickCount() | 1;
    if (g_writeWant[i] && write) {
        *value = g_writeVal[i];
        *write = true;
        g_writeWant[i] = 0;
    }
    g_vals[i] = *value;
    // log changes (not the speed and voltage, they change all the time)
    if (i == g_velocity || i == g_volt || i == g_blinkL || i == g_blinkR) return;
    const char* name = g_var[i].c_str();
    if (std::strncmp(name, "PAX_", 4) == 0 && std::strstr(name, "_Open")) return;
    // doors move smoothly: log only closed / moving / open
    float v = *value;
    if (std::strncmp(name, "door_", 5) == 0) v = v < 0.02f ? 0.f : v > 0.98f ? 1.f : 0.5f;
    if (!(std::fabs(g_logged[i] - v) < 0.001f)) {
        g_logged[i] = v;
        Log("%s = %g", name, v);
    }
}

void __stdcall AccessTrigger(unsigned short i, bool* active)
{
    std::lock_guard<std::mutex> g(g_lock);
    if (i >= g_trig.size() || !active) return;
    // The game compares this with the last frame: false -> true presses the key (runs the trigger), true -> false lets it
    // go (runs <trigger>_off by itself). So a press is one frame true and at least one frame false.
    bool down = g_hold[i] != 0;
    if (!down && g_fire[i] > 0 && !g_down[i]) { down = true; g_fire[i]--; }
    g_down[i] = down ? 1 : 0;
    if (down) *active = true;
}

void __stdcall AccessSystemVariable(unsigned short, float*, bool*) {}

// Only read: the bus's manufacturer and model (openOMSI; see [stringvarlist] in the .opl).
void __stdcall AccessStringVariable(unsigned short i, wchar_t* text, bool*)
{
    if (i > 1 || !text) return;
    std::string s;
    for (int k = 0; k < 120 && text[k]; k++) {
        wchar_t c = text[k];
        s += c > 126 || c < 32 || c == L';' || c == L'=' ? '?' : static_cast<char>(c);
    }
    std::lock_guard<std::mutex> g(g_lock);
    g_busAt[i] = GetTickCount();
    if (s != g_bus[i]) { g_bus[i] = s; Log("bus %s: %s", i == 0 ? "manufacturer" : "model", s.c_str()); }
}

} // extern "C"
