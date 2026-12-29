// Variables and triggers of the stock MAN NL202 / NG272 scripts (OMSI 2 2.2.032). The .opl lists them in this order;
// OMSI calls AccessVariable / AccessTrigger with the index in that list.
#pragma once
// At most 100: other plugin authors report that OMSI 2 ignores what comes after the 100th variable.
static const char* const kVars[] = {
    "lights_sw_blinker",       // 0 off, 1 left, 2 right
    "lights_sw_warnblinker",   // hazards 0 / 1
    "cp_schluessel_rot",       // light key: 0 off, 0.5 parking, 1 low beam
    "cp_licht_front_fogs_active", // front fog lights on (Kescrole)
    "cp_licht_rear_fogs_active",  // rear fog light on (Kescrole)
    "cp_lightswitch_rot",      // light switch of the Kescrole buses (Iveco / Irisbus): 0 off, 0.5 parking, 1 low beam
    "lights_sw_fern",          // high beam switch 0 / 1
    "lights_abbl",             // low beam lamp
    "lights_stand",            // parking lamp (both lamps tell the app where the light switch is on buses it does not know)
    "cp_licht_nebelschw_sw",   // front fog switch
    "cp_wischer_einaus_sw",    // wipers on
    "cp_wischer_intervall_sw", // interval
    "cp_wischer_schnell_sw",   // fast
    "cockpit_gangR",           // gear buttons
    "cockpit_gangN",
    "cockpit_gang3",
    "bremse_feststell",        // parking brake
    "bremse_halte",            // bus stop brake
    "cp_kneeling_sw",          // kneeling switch
    "bremse_kneeling",         // kneeling active
    "door_0",                  // door positions (0 closed .. 1 open)
    "door_2",
    "door_4",
    "cp_retarder_sw",
    "elec_busbar_main",        // voltage: lights and doors need power
    "Velocity",                // km/h
    "lights_blinker_l",        // blinking lamps (for the dashboard)
    "lights_blinker_r",
    "cp_taster_nebelschluss_target", // rear fog light switch 0 / 1
    "door_1", "door_3", "door_6",   // the other door leaves (buses name them door_0 .. door_n)
    "bremse_halte_sw",         // bus stop brake switch (Num -)
    "cp_kneel_down_mode",      // kneeling down / up buttons (Irisbus, Citaro and other add-ons)
    "cp_retarder_sw_direkt",   // retarder without the brake pedal (MAN: stage 2)
    "antrieb_retarder",        // the retarder is braking
    "cockpit_retarderhebel",   // retarder lever of some add-ons
    "FrontFogLight",           // front fog lights of some add-ons (taster_frontfoglight)
    "antrieb_getr_gang",       // the gear the gearbox is in (automatic and manual buses)
    "hebel_ratardera",
    "haltewunsch",             // stop requested by a passenger
    // set by OMSI itself for every bus: a passenger wants to get off at exit n; the bus script
    // reports which exits and entries are open. These tell which doors a stop needs.
    "PAX_Exit0_Req", "PAX_Exit0_Open",
    "PAX_Exit1_Req", "PAX_Exit1_Open", "PAX_Entry0_Open", "PAX_Entry1_Open",
    "PAX_Exit2_Req", "PAX_Exit2_Open",
    "PAX_Exit3_Req", "PAX_Exit3_Open",
    "PAX_Exit4_Req", "PAX_Exit4_Open",
    "PAX_Exit5_Req", "haltewunsch_4",
    // Other names for the same switches, from a scan of more than 1,000 bus scripts (OMSI only asks for the ones a bus has,
    // so the app knows which kind of bus it is; see the tables in app/OmsiLink.cs).
    // light switch
    "vdv_lichtschalter_rot_mode", "light_mode", "lightswitch_mode", "exteriorLightSwitchState",
    "cp_drehschalter_mode",    // Lion's City (door-3 / NLC scripts): 0 off, 1 automatic, 2 parking, 3 low beam, 4 / 5 pulled for fog lights
    "MMC_DashLightSwitch_rot_mode", "C2_CP_Lichtdrehschalter_pos",
    "lights_sw_fern_blink", "cockpit_fernlichthebel", "lichthupe", "lightswitch_pull_mode", "C2_CP_Blinkerhebel_licht_pos",
    // signals of the C2 Family: -1 left, 0 off, 1 right; hazard lights
    "C2_CP_Blinkerhebel_pos", "C2_CP_Blinker_warn",
    // wipers
    "Wipermode", "wiperstopping", "wiper_mode_count", "cockpit_indicatorStalk_Wiper_rot", "cockpit_wischer_drehschalter_mode",
    "C2_CP_Scheibenwischerstufe_pos",
    // fog lights
    "cp_nebel_targeton", "cp_frontfogs_switch", "C2_CP_Lichtdrehschalter_y_pos", "lights_sw_nebel", "cp_licht_nebelschluss_sw",
    "cp_drehschalter_Nebelschein", "Nebelscheinwerfer_req", "cp_drehschalter_Nebelschl",   // Lion's City
    // bus stop brake, door release, kneeling
    "cp_tuerfreigabe_sw_anim", "door0", "door2",   // Lion's City
    "cp_brakevalve_licht", "C2_Bremse_Haltestellenbremse_sw",
    "C2_CP_Kneeling", "cp_kneeling_targeton", "kneeling", "kneel_allowed", "kneel_mode", "BusKneeling",
    "swiatla_sw", "przeciwmglowe_przod", "lights_nebelschluss",   // Urbino IV: light switch 0 / 0.5 / 1, front fog switch, rear fog switch
    "in_front_door_lock_button", "cp_kneeling",   // Conecto 628: door buttons shifted by one (0) or not (1); the bus is lowered
    "cockpit_gangD",           // D is lit (Lion's City)
};
static const char* const kTriggers[] = {
    "blinker_left_set", "blinker_right_set", "blinker_off",
    "blinker_warn_toggle", "blinker_warn_toggle_off",
    "kw_standlicht_toggle", "kw_scheinwerfer_toggle",
    "kw_fernlicht_toggle", "kw_fernlicht_toggle_off",
    "cp_licht_nebelschw_sw", "taster_nebelschluss", "taster_nebelschluss_off",
    "kw_wipermode_up", "cp_wischer_intervall_toggle", "cp_wischer_schnell_toggle",
    "cp_wischer_wascher_button", "cp_wischer_wascher_button_off",
    "horn", "horn_off",
    "automatic_D", "automatic_D_off", "automatic_N", "automatic_N_off", "automatic_R", "automatic_R_off",
    "parking_brake_toggle",
    "cp_kneeling_toggle",
    "bus_doorfront0", "bus_doorfront0_off", "bus_doorfront1", "bus_doorfront1_off", "bus_dooraft",
    "bus_doorfront5",
    "bus_doorfront2",
    "bus_doorfront2_off",
    "bus_doorfront3",
    "bus_doorfront3_off",
    "bus_doorfront4",
    "bus_doorfront4_off",
    "cp_kneelDn",
    "cp_kneelDn_off",
    "cp_kneelUp",
    "cp_kneelUp_off",
    "cp_retarder_toggle",
    "taster_frontfoglight",
    "cp_retarder_plus",
    "cp_retarder_plus_off",
    "cp_retarder_minus",
    "cp_retarder_minus_off",
    "280_cp_retarder_toggle",
    "280_cp_retarder_direkt_toggle",
    "retarder_aufschalten",
    "retarder_abschalten",
    "retarder_abschalten_off",
    "retarder_wiecej",
    "retarder_mniej",
    "cp_kneel_down_toggle",
    "cp_kneel_down_toggle_off",
    "cp_kneel_up_toggle",
    "cp_kneel_up_toggle_off",
    "cp_retarder_direkt_toggle",
    "cp_licht_front_fogs_toggle",
    "cp_licht_front_fogs_toggle_off",
    "cp_licht_rear_fogs_toggle",
    "cp_licht_rear_fogs_toggle_off",
    "frontfogs_pressed", "cp_nebel_toggleon", "cp_nebel_toggleoff", "cp_licht_nebelschluss_toggle",
    "280_bremse_halte_toggle",
    "C2_CP_BT_Kneeling", "C2_CP_BT_Kneeling_off", "cp_kneeling_toggleon", "cp_kneeling_toggleoff", "cp_kneeling_toggleon_off", "cp_kneeling_toggleoff_off", "kneelSwitch", "cp_kneeling_switch", "cluster_kneeling_down", "cluster_kneeling_up", "vdv_kneel_down", "vdv_kneel_up",
    "kw_scheinwerfer_up", "kw_scheinwerfer_down", "cp_kneeling",
    "cp_kneeling2_toggle", "bus_20h-switch",                        // Conecto 628: raise (cp_kneeling_toggle only lowers)
    "cp_kneel_down", "cp_kneel_up",               // Masterbus Gen 3 / Masterdeck
    "cp_przeciwprzod", "cp_przeciwtyl",           // Urbino IV: front / rear fog light
};
constexpr int kVarCount = sizeof(kVars) / sizeof(kVars[0]);
constexpr int kTrigCount = sizeof(kTriggers) / sizeof(kTriggers[0]);
