cmake_minimum_required(VERSION 3.20)
project(openstalk_plugin LANGUAGES CXX)

set(SCS_SDK_DIR "${CMAKE_CURRENT_SOURCE_DIR}/sdk" CACHE PATH "SCS SDK root folder (the one that contains include/)")

if(NOT EXISTS "${SCS_SDK_DIR}/include/scssdk_input.h")
  message(FATAL_ERROR
    "SCS SDK not found in '${SCS_SDK_DIR}'.\n"
    "Download the SCS Telemetry/Input SDK (1.14 or newer) from https://modding.scssoft.com/wiki/Documentation/Engine/SDK/Telemetry "
    "and extract it so that '${SCS_SDK_DIR}/include/scssdk_input.h' exists, or pass -DSCS_SDK_DIR=<path>.")
endif()

if(NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
  message(FATAL_ERROR "Build x64 only (cmake -A x64). ETS2/ATS are 64-bit.")
endif()

add_library(openstalk_plugin SHARED src/plugin.cpp src/openstalk_plugin.def)
target_include_directories(openstalk_plugin PRIVATE "${SCS_SDK_DIR}/include")
target_compile_features(openstalk_plugin PRIVATE cxx_std_17)
target_compile_definitions(openstalk_plugin PRIVATE UNICODE _UNICODE _CRT_SECURE_NO_WARNINGS)
# version comes from build.ps1 (the app's <Version>), so app and plugin always show the same number
set(OSB_VERSION "" CACHE STRING "Version string compiled into the plugin")
if(OSB_VERSION)
  target_compile_definitions(openstalk_plugin PRIVATE OSB_VERSION="${OSB_VERSION}")
endif()

if(MSVC)
  # Static CRT: no Visual C++ redistributable needed on the player's PC
  set_property(TARGET openstalk_plugin PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
  target_compile_options(openstalk_plugin PRIVATE /W4 /utf-8 /permissive-)
endif()
