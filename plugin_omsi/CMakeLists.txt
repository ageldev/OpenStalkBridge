cmake_minimum_required(VERSION 3.20)
project(openstalk_omsi LANGUAGES CXX)

# OMSI 2 is a 32-bit program, so is its plugin
if(NOT CMAKE_SIZEOF_VOID_P EQUAL 4)
  message(FATAL_ERROR "Build 32-bit only (cmake -A Win32). OMSI 2 is 32-bit.")
endif()

add_library(openstalk_omsi SHARED src/plugin.cpp src/openstalk_omsi.def)
target_compile_features(openstalk_omsi PRIVATE cxx_std_17)
target_compile_definitions(openstalk_omsi PRIVATE _CRT_SECURE_NO_WARNINGS)
target_link_libraries(openstalk_omsi PRIVATE ws2_32)
set(OSB_VERSION "" CACHE STRING "Version string compiled into the plugin")
if(OSB_VERSION)
  target_compile_definitions(openstalk_omsi PRIVATE OSB_VERSION="${OSB_VERSION}")
endif()
if(MSVC)
  # static CRT: no Visual C++ redistributable needed on the player's PC
  set_property(TARGET openstalk_omsi PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
  target_compile_options(openstalk_omsi PRIVATE /W4 /utf-8 /permissive-)
endif()
