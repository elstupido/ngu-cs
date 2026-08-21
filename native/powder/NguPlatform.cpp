// NguPlatform — The Powder Toy's frontend contract, with no window behind it.
//
// Copyright (C) 2026 elstupido
//
// Part of ngu (https://github.com/elstupido/ngu), an addition to The Powder Toy
// (Copyright (C) 2008-2011 Stanislaw K Skowronek, Copyright (C) 2011-2026 Simon
// Robertshaw, Copyright (C) 2016-2026 jacob1, and contributors). GNU General
// Public License v3 or later; see LICENSE at the root of this repository.
//
// WHAT THIS IS
//
// PowderToySDL.h declares what the interface expects of whatever is hosting it:
// a clock, a clipboard, the state of the modifier keys, somewhere to put a
// finished frame, and a handful of window chores. PowderToySDL.cpp answers all
// of that with SDL. This file answers it with nothing at all, because ngu draws
// the interface into a texture and feeds it events from WPF.
//
// The important discovery is that the list is short and flat. The interface
// does not reach into SDL — it calls these. Graphics, where every pixel is
// actually drawn, has no idea SDL exists. So swapping the frontend is a matter
// of answering twenty questions differently, not of porting a renderer.
//
// Almost everything here is deliberately empty. An empty implementation of
// SaveWindowPosition is not a stub to be filled in later: there is no window,
// so there is no position, and the honest answer is to do nothing.

#include "PowderToySDL.h"
#include "client/Client.h"

#include <chrono>

#ifdef WIN
#include <windows.h>
#endif

// The globals PowderToySDL.h promises. Nothing here reads the SDL handles —
// they exist because the header declares them and the interface links against
// them — so they stay null for the life of the process.
int desktopWidth = 1280;
int desktopHeight = 720;
SDL_Window *sdl_window = nullptr;
SDL_Renderer *sdl_renderer = nullptr;
SDL_Texture *sdl_texture = nullptr;
bool momentumScroll = true;
bool showAvatars = false;
bool showLargeScreenDialog = false;
int mousex = 0;
int mousey = 0;
int mouseButton = 0;
bool mouseDown = false;
bool calculatedInitialMouse = true;
bool hasMouseMoved = false;

namespace
{
// The modifier state, as the host last reported it. The interface asks for this
// rather than being told, so it has to be kept somewhere it can be asked for.
int g_modifiers = 0;

const auto g_start = std::chrono::steady_clock::now();
} // namespace

/// Tell the platform which modifiers are held. Called by the shim on every key
/// event, because the interface reads them through GetModifiers rather than
/// taking them as arguments.
void NguSetModifiers(int modifiers)
{
	g_modifiers = modifiers;
}

int GetModifiers()
{
	return g_modifiers;
}

unsigned int GetTicks()
{
	return (unsigned int)std::chrono::duration_cast<std::chrono::milliseconds>(
		std::chrono::steady_clock::now() - g_start).count();
}

uint64_t GetNowNs()
{
	return (uint64_t)std::chrono::duration_cast<std::chrono::nanoseconds>(
		std::chrono::steady_clock::now() - g_start).count();
}

// The clipboard is real, because copying a stamp out of the simulation and
// pasting it back is a thing people do constantly and a dead clipboard would
// be felt immediately.
void ClipboardPush(ByteString text)
{
#ifdef WIN
	if (!OpenClipboard(nullptr))
	{
		return;
	}
	EmptyClipboard();
	auto utf16 = text.FromUtf8().ToWString();
	auto bytes = (utf16.size() + 1) * sizeof(wchar_t);
	if (auto handle = GlobalAlloc(GMEM_MOVEABLE, bytes))
	{
		if (auto *into = GlobalLock(handle))
		{
			std::memcpy(into, utf16.c_str(), bytes);
			GlobalUnlock(handle);
			SetClipboardData(CF_UNICODETEXT, handle);
		}
		else
		{
			GlobalFree(handle);
		}
	}
	CloseClipboard();
#else
	(void)text;
#endif
}

ByteString ClipboardPull()
{
#ifdef WIN
	if (!OpenClipboard(nullptr))
	{
		return "";
	}
	ByteString out = "";
	if (auto handle = GetClipboardData(CF_UNICODETEXT))
	{
		if (auto *from = (const wchar_t *)GlobalLock(handle))
		{
			out = String(std::wstring(from)).ToUtf8();
			GlobalUnlock(handle);
		}
	}
	CloseClipboard();
	return out;
#else
	return "";
#endif
}

/// The interface asking for a frame to be shown. ngu reads the finished buffer
/// straight off Engine's Graphics when it wants one, so there is nothing to
/// push anywhere and this is where the SDL blit used to be.
void blit(pixel *vid)
{
	(void)vid;
}

// Window chores, all of which belong to a window ngu does not have. The widget
// owns its own size, position and lifetime, and the interface is a texture
// inside it rather than a thing that can resize or close anything.
void SDLOpen() {}
void SDLClose() {}
void SDLSetScreen() {}
void LoadWindowPosition() {}
void SaveWindowPosition() {}
void LargeScreenDialog() {}
void ApplyFpsLimit() {}

// Text entry. The interface drives its own text fields off the key events it is
// given, and there is no IME composition window to place, so these are the
// no-ops that leaves.
void StartTextInput() {}
void StopTextInput() {}
void SetTextInputRect(int x, int y, int w, int h)
{
	(void)x; (void)y; (void)w; (void)h;
}

void TickClient()
{
	Client::Ref().Tick();
}

// The loop that is not ours. ngu steps the interface from its own thread, one
// call at a time, so there is no loop to enter and nothing to schedule. These
// exist because the header declares them.
void MainLoop() {}

std::optional<uint64_t> EngineProcess()
{
	return std::nullopt;
}

// Platform::InvokeMain calls this, and Platform is inside libcommon, so the
// symbol has to exist even though nothing in a DLL will ever reach it: a
// library has no command line and is never entered at main. It is here so the
// linker is satisfied rather than because it does anything, and it says so if
// it is ever somehow called.
extern "C" int Main(int argc, char *argv[])
{
	(void)argc;
	(void)argv;
	return 1;
}
