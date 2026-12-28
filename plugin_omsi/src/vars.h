// Variables and triggers of the stock MAN NL202 / NG272 scripts (OMSI 2 2.2.032). The .opl lists them in this order;
// OMSI calls AccessVariable / AccessTrigger with the index in that list.
#pragma once
static const char* const kVars[] = {
    "lights_sw_blinker",       // 0 off, 1 left, 2 right
    "lights_sw_warnblinker",   // hazards 0 / 1
    "cp_schluessel_rot",       // light key: 0 off, 0.5 parking, 1 low beam
    "lights_sw_fern",          // high beam switch 0 / 1
    "lights_fern",             // high beam lamp
    "lights_abbl",             // low beam lamp
    "lights_stand",            // parking lamp
    "cp_licht_nebelschw_sw",   // front fog switch
    "lights_nebelschluss",     // rear fog lamp
    "cp_wischer_einaus_sw",    // wipers on
    "cp_wischer_intervall_sw", // interval
    "cp_wischer_schnell_sw",   // fast
    "cp_wischer_wascher_sw",   // washer
    "cockpit_hupe",            // horn
    "cockpit_gangR",           // gear buttons
    "cockpit_gangN",
    "cockpit_gang2",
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
    "door_1", "door_3", "door_5", "door_6", "door_7",   // the other door leaves (buses name them door_0 .. door_n)
    "bremse_halte_sw",         // bus stop brake switch (Num -)
    "cp_kneel_down_mode",      // kneeling down / up buttons (Irisbus, Citaro and other add-ons)
    "cp_kneel_up_mode",
    "cp_retarder_sw_direkt",   // retarder without the brake pedal (MAN: stage 2)
    "antrieb_retarder",        // the retarder is braking
    "cockpit_retarderhebel",   // retarder lever of some add-ons
    "FrontFogLight",           // front fog lights of some add-ons (taster_frontfoglight)
    "antrieb_getr_gang",       // the gear the gearbox is in (automatic and manual buses)
    "hebel_ratardera",
    "haltewunsch",             // stop requested by a passenger
    "haltewunschlampe",        // the "stop" lamp
    // set by OMSI itself for every bus: a passenger wants to get off at exit n / board at entry n; the bus script
    // reports which exits are open. These tell which doors a stop needs.
    "PAX_Exit0_Req", "PAX_Exit0_Open", "PAX_Entry0_Req",
    "PAX_Exit1_Req", "PAX_Exit1_Open", "PAX_Entry1_Req",
    "PAX_Exit2_Req", "PAX_Exit2_Open", "PAX_Entry2_Req",
    "PAX_Exit3_Req", "PAX_Exit3_Open", "PAX_Entry3_Req",
    "PAX_Exit4_Req", "PAX_Exit4_Open", "PAX_Entry4_Req",
    "PAX_Exit5_Req", "PAX_Exit5_Open", "PAX_Entry5_Req",
    "PAX_Exit6_Req", "PAX_Exit6_Open", "PAX_Entry6_Req",
    "PAX_Exit7_Req", "PAX_Exit7_Open", "PAX_Entry7_Req",
    "cruisecontrol_active",    // cruise control on (Iveco Crossway by Kescrole)
    "cockpit_tempomat_ein",    // cruise control on (Mercedes Citaro C2)
    "cruisecontrol_target",    // cruise speed km/h (Crossway)
    "speedlimiter_active",     // speed limiter on (Crossway)
    "cockpit_tempomat_set",    // cruise speed km/h (Citaro C2)
    "cockpit_limiter_ein",     // speed limiter on (Citaro C2)
    "cockpit_limiter_set",     // speed limiter km/h (Citaro C2)
    "cockpit_limittempo_standby", // Citaro C2: after "off" the first lever push only wakes the system up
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
    "parking_brake_set", "parking_brake_release", "parking_brake_toggle",
    "cp_kneeling_toggle",
    "bus_doorfront0", "bus_doorfront0_off", "bus_doorfront1", "bus_doorfront1_off", "bus_dooraft",
    "bus_doorfront5",
    "bus_doorfront2",
    "bus_doorfront2_off",
    "bus_doorfront3",
    "bus_doorfront3_off",
    "bus_doorfront4",
    "bus_doorfront4_off",
    "cp_kneeldn",
    "cp_kneeldn_off",
    "cp_kneelup",
    "cp_kneelup_off",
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
    // cruise control: only a few buses have one (Iveco Crossway by Kescrole, Mercedes Citaro C2)
    "cruise_toggle",
    "cruise_toggle_off",
    "cruise_plus",
    "cruise_plus_off",
    "cruise_minus",
    "cruise_minus_off",
    "tempomat_aufschalten",
    "tempomat_aufschalten_off",
    "tempomat_abschalten",
    "tempomat_abschalten_off",
    "Lenkrad_Tempomat",
    "Lenkrad_Off",
    "Lenkrad_Limiter",
    "limiter_toggle",
    "limiter_toggle_off",
};
constexpr int kVarCount = sizeof(kVars) / sizeof(kVars[0]);
constexpr int kTrigCount = sizeof(kTriggers) / sizeof(kTriggers[0]);
