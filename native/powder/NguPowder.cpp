// NguPowder — a headless C ABI over The Powder Toy's simulation and renderer.
//
// Copyright (C) 2026 elstupido
//
// This file is part of ngu (https://github.com/elstupido/ngu) and is an
// addition to The Powder Toy:
//
//   The Powder Toy — Copyright (C) 2008-2011 Stanislaw K Skowronek,
//   Copyright (C) 2011-2026 Simon Robertshaw, Copyright (C) 2016-2026 jacob1,
//   and The Powder Toy contributors. https://github.com/The-Powder-Toy/The-Powder-Toy
//
// This program is free software: you can redistribute it and/or modify it
// under the terms of the GNU General Public License as published by the Free
// Software Foundation, either version 3 of the License, or (at your option)
// any later version. See the LICENSE file at the root of this repository.
//
// WHAT THIS IS AND WHY IT EXISTS
//
// The Powder Toy is an SDL2 application: main() owns a window, an event loop
// and a GUI. ngu wants none of that — it wants the simulation stepped and a
// framebuffer handed over, to draw behind a number in a WPF widget.
//
// Upstream already separates the parts that make that possible. The `render`
// tool (src/PowderToyRenderer.cpp) loads a save, renders it and writes a PNG
// without ever opening a window, which proves Simulation and Renderer stand up
// with no GUI attached. This file is that same path with a clock added: load,
// step, render, repeat, and hand out the pixels over a C ABI that P/Invoke can
// reach.
//
// It deliberately owns no threads, no timing and no policy. The caller decides
// when a frame happens. Everything here is a synchronous call.

#include "graphics/Renderer.h"
#include "graphics/RendererFrame.h"
#include "client/GameSave.h"
#include "simulation/Simulation.h"
#include "simulation/SimulationData.h"
#include "simulation/Air.h"
#include "common/String.h"
#include "prefs/GlobalPrefs.h"
#include "SimulationConfig.h"

// The interactive half. Everything below this line is only reached once the
// player asks to control the powder; the wallpaper path above never touches it.
#include "gui/interface/Engine.h"
#include "gui/game/GameController.h"
#include "gui/game/GameView.h"
#include "graphics/Graphics.h"
#include "client/Client.h"
#include <SDL.h>
#include "client/SaveFile.h"
#include "client/http/requestmanager/RequestManager.h"
#include "simulation/SaveRenderer.h"
#include "gui/game/Favorite.h"
#include "gui/game/IntroText.h"
#include "common/platform/Platform.h"

#include <json/json.h>

#include <cstdint>
#include <cstring>
#include <memory>
#include <string>
#include <vector>

#ifdef _WIN32
#define NGU_API extern "C" __declspec(dllexport)
#else
#define NGU_API extern "C" __attribute__((visibility("default")))
#endif

namespace
{
// SimulationData is an ExplicitSingleton: exactly one may exist per process,
// and it asserts if a second is constructed. Simulation and Renderer both
// reach it through Ref(), so it has to outlive every instance. One per
// process, created with the first instance and never torn down.
std::unique_ptr<SimulationData> g_simulationData;

// Newtonian gravity asks GlobalPrefs whether to let FFTW measure its plan
// (slower to set up, faster to run) at the moment it builds one, so the
// singleton has to exist before any save with gravity loads.
//
// The wallpaper path only ever reads. The interface writes — preferences,
// stamps, autosaves — and writes them relative to the working directory, which
// for a game launched from Steam is a directory it must not touch. That is what
// ngu_powder_data_dir is for, and calling it first is not optional.
std::unique_ptr<GlobalPrefs> g_prefs;

// The interface's own singletons.
//
// Every one of these is an ExplicitSingleton: it registers itself on
// construction and is reached everywhere else through Ref(). They have to be
// built explicitly and in this order — upstream keeps them in a struct whose
// field order IS the order, because they are torn down in reverse — and
// calling Ref() on one that was never built is a null dereference rather than
// a lazy construction. That mistake costs an access violation the first time
// the interface is asked for.
//
// Process-wide rather than per-instance, because that is what a singleton
// means. Once up they stay up: only one widget exists, and standing the
// interface down is about the GameController rather than about these.
http::RequestManagerPtr g_requests;
std::unique_ptr<Client> g_client;
std::unique_ptr<SaveRenderer> g_saveRenderer;
std::unique_ptr<Favorite> g_favorite;
std::unique_ptr<ui::Engine> g_engine;
bool g_engineUp = false;

struct Instance
{
	std::unique_ptr<Simulation> sim;
	std::unique_ptr<Renderer> ren;

	// The authors tree out of the last save loaded, serialised once at load.
	// This is The Powder Toy's own provenance chain — who made the save, and
	// whose work is nested inside it — and ngu shows it rather than inventing
	// an attribution scheme of its own.
	std::string authors;

	bool loaded = false;

	// The bytes of the scenario currently on. Kept so that entering control
	// mode can hand the interface what is already playing rather than making
	// the player pick something again.
	std::vector<char> bytes;

	// The interactive interface, built only when asked for and destroyed the
	// moment it is not. Null in wallpaper mode, which is the usual case.
	std::unique_ptr<GameController> controller;

	bool Controlling() const
	{
		return controller != nullptr;
	}
};

// Everything GameModel::SaveToSimParameters does, minus the parts that need a
// GameModel. Simulation::Load does NOT do this itself, and the difference is
// not cosmetic: a save authored with Newtonian gravity on behaves nothing like
// the same save with it off.
void ApplySaveOptions(Simulation &sim, const GameSave &save)
{
	sim.gravityMode = save.gravityMode;
	sim.customGravityX = save.customGravityX;
	sim.customGravityY = save.customGravityY;
	sim.air->airMode = save.airMode;
	sim.air->ambientAirTemp = save.ambientAirTemp;
	sim.air->edgePressure = save.edgePressure;
	sim.air->edgeVelocityX = save.edgeVelocityX;
	sim.air->edgeVelocityY = save.edgeVelocityY;
	sim.air->vorticityCoeff = save.vorticityCoeff;
	sim.air->convectionMode = save.convectionMode;
	sim.edgeMode = save.edgeMode;
	sim.legacy_enable = save.legacyEnable;
	sim.water_equal_test = save.waterEEnabled;
	sim.aheat_enable = save.aheatEnable;
	sim.EnableNewtonianGravity(save.gravityEnable);
	sim.frameCount = save.frameCount;

	// A save may carry the RNG state it was recorded with. Honouring it is
	// what "ensureDeterminism" saves expect; without it they diverge.
	if (save.hasRngState)
	{
		sim.rng.state(save.rngState);
	}
	else
	{
		sim.rng = RNG();
	}
	sim.ensureDeterminism = save.ensureDeterminism;
}
} // namespace

/// Point the library at a folder it may write in, and work from there.
///
/// The interface keeps preferences, stamps and autosaves, and it keeps them
/// relative to the working directory — which for a game launched from Steam is
/// the install directory, somewhere it has no business writing. Upstream solves
/// this by changing directory at startup (see the ddir handling in
/// PowderToy.cpp) and this is the same move, with the destination chosen by the
/// host rather than guessed.
///
/// Call it once, before anything else. Safe for the host only because ngu
/// resolves its own files from the executable's directory rather than the
/// working one; a host that used relative paths could not do this.
NGU_API int ngu_powder_data_dir(const char *path)
{
    if (!path || !*path)
    {
        return 0;
    }

    try
    {
        auto where = ByteString(path);
        Platform::MakeDirectory(where);
        if (!Platform::ChangeDir(where))
        {
            return 0;
        }
        Platform::sharedCwd = Platform::GetCwd();
        return 1;
    }
    catch (...)
    {
        return 0;
    }
}

/// Create an instance. Null if the simulation could not be built.
NGU_API void *ngu_powder_new(void)
{
	try
	{
		if (!g_prefs)
		{
			g_prefs = std::make_unique<GlobalPrefs>();
		}
		if (!g_simulationData)
		{
			g_simulationData = std::make_unique<SimulationData>();
		}

		auto self = std::make_unique<Instance>();
		self->sim = Simulation::Factory();
		self->ren = std::make_unique<Renderer>();
		self->ren->sim = self->sim.get();

		// Upstream's defaults for a save being shown rather than edited:
		// decoration on, no debug furniture, no grid.
		RendererSettings settings;
		settings.decorationLevel = RendererSettings::decorationEnabled;
		self->ren->ApplySettings(settings);
		self->ren->ClearAccumulation();
		self->ren->Clear();

		return self.release();
	}
	catch (...)
	{
		// Nothing may cross the ABI. A caller that gets null asks why through
		// its own channel.
		return nullptr;
	}
}

/// Destroy an instance. Null is a no-op.
NGU_API void ngu_powder_free(void *handle)
{
	delete static_cast<Instance *>(handle);
}

/// The simulation's dimensions. Fixed by the build, but asked rather than
/// assumed so the managed side never hard-codes a number that upstream owns.
NGU_API void ngu_powder_size(int *width, int *height)
{
	if (width)
	{
		*width = XRES;
	}
	if (height)
	{
		*height = YRES;
	}
}

/// Load a save, in the bytes of a .cps/.stm file. Returns 1 on success.
NGU_API int ngu_powder_load(void *handle, const unsigned char *data, int length)
{
	auto *self = static_cast<Instance *>(handle);
	if (!self || !data || length <= 0)
	{
		return 0;
	}

	try
	{
		std::vector<char> raw(
			reinterpret_cast<const char *>(data),
			reinterpret_cast<const char *>(data) + length);

		// wantAuthors: keep the provenance chain the format carries.
		auto save = std::make_unique<GameSave>(raw, true);

		self->authors.clear();
		if (save->authors.size())
		{
			Json::StreamWriterBuilder builder;
			builder["indentation"] = "";
			self->authors = Json::writeString(builder, save->authors);
		}

		// The order upstream uses in GameModel::SetSave: options first, then
		// wipe, then load. Loading into a simulation still holding the last
		// scenario's air and gravity is how you get a save that behaves like
		// the one before it.
		ApplySaveOptions(*self->sim, *save);
		self->sim->clear_sim();
		self->sim->Load(save.get(), true, { 0, 0 });

		// Signs are the little bracketed labels authors leave in a save —
		// "thanks for fp", an arrow pointing at the reactor core. The renderer
		// draws them as part of the simulation, which is right in the game and
		// wrong behind a number: stray text over the wallpaper reads as the
		// widget having gone wrong. The scenario is the picture; whatever the
		// author wanted to say about it is credited in the interface instead.
		self->sim->signs.clear();

		self->ren->ClearAccumulation();
		self->ren->Clear();

		// Fire and glow are accumulated across frames, so a freshly loaded
		// save renders cold on its first frame and warms up over the next
		// second — visible as a scenario that fades up rather than appearing.
		// Upstream's thumbnail renderer settles it in one go for exactly this
		// reason, and a scenario being switched to wants the same courtesy.
		self->ren->ApproximateAccumulation();

		self->bytes = std::move(raw);
		self->loaded = true;

		// If the interface is up, it owns the simulation rather than this one,
		// so the scenario has to be handed over to it instead.
		if (self->Controlling())
		{
			auto handOver = std::make_unique<GameSave>(self->bytes, true);
			auto file = std::make_unique<SaveFile>(ByteString(""));
			file->SetGameSave(std::move(handOver));
			self->controller->LoadSaveFile(std::move(file));
		}

		return 1;
	}
	catch (...)
	{
		// A save from a newer version, a truncated download, garbage. The
		// caller keeps whatever was on before.
		return 0;
	}
}

/// Advance the simulation by one frame.
NGU_API void ngu_powder_step(void *handle)
{
	auto *self = static_cast<Instance *>(handle);
	if (!self || !self->loaded)
	{
		return;
	}

	try
	{
		if (self->Controlling())
		{
			// The interface owns the simulation now, and steps it itself.
			// This is upstream's own loop order from PowderToySDL: Tick
			// first for the interface, then SimTick for the physics. Draw
			// belongs to render, so that a caller free to skip frames skips
			// drawing rather than skipping time.
			auto &engine = ui::Engine::Ref();
			engine.Tick();
			engine.SimTick();
			return;
		}

		// The whole of a tick, as GameModel::UpdateUpTo drives it once the
		// Lua event dispatch and frame timing are taken out — and both are
		// out, because this builds with lua=none and times nothing.
		self->sim->BeforeSim(true);
		self->sim->UpdateParticles(0, NPART);
		self->sim->AfterSim();
	}
	catch (...)
	{
	}
}

/// Draw the current state into `out`, which must hold XRES*YRES uint32s.
NGU_API void ngu_powder_render(void *handle, uint32_t *out)
{
	auto *self = static_cast<Instance *>(handle);
	if (!self || !out)
	{
		return;
	}

	try
	{
		if (self->Controlling())
		{
			auto &engine = ui::Engine::Ref();
			engine.Draw();

			// The interface draws into a buffer of its own size — wider and
			// taller than the simulation, because the element menu and the
			// status bar live in the difference. It is contiguous, so unlike
			// the renderer's frame there is no stride to step around.
			const auto size = engine.g->Size();
			std::memcpy(out, engine.g->Data(),
				(size_t)size.X * (size_t)size.Y * sizeof(uint32_t));

			// Same missing alpha as below: a `pixel` has nothing in its top
			// byte, and anything reading BGRA needs it opaque.
            for (size_t i = 0, n = (size_t)size.X * (size_t)size.Y; i < n; i++)
			{
				out[i] |= 0xFF000000u;
			}
			return;
		}

		self->ren->Clear();
		self->ren->RenderSimulation();

		// Two things are going on in this loop, and both are load-bearing.
		//
		// The renderer's frame is WINDOW.X wide but only RES.Y tall — it is
		// sized for the game's window, where the element menu sits to the
		// right of the simulation. Only the first XRES of each row is the
		// simulation, so this reads row by row at the frame's own stride. A
		// flat copy of XRES*YRES would shear the picture.
		//
		// And a `pixel` is documented in Pixel.h as blue, green, red, then
		// zero — the top byte is not alpha, it is nothing. Handed to anything
		// expecting BGRA that reads as fully transparent, so the opaque byte
		// goes on here rather than leaving every caller to remember.
		const auto &video = self->ren->GetVideo();
		const uint32_t *src = video.data();
		const int stride = video.Size().X;

		for (int y = 0; y < YRES; y++)
		{
			const uint32_t *row = src + (size_t)y * stride;
			uint32_t *dst = out + (size_t)y * XRES;
			for (int x = 0; x < XRES; x++)
			{
				dst[x] = row[x] | 0xFF000000u;
			}
		}
	}
	catch (...)
	{
	}
}

/// How many particles are alive. Zero means the scenario has burnt out, which
/// is how the caller notices a save that was supposed to run forever did not.
NGU_API int ngu_powder_parts(void *handle)
{
	auto *self = static_cast<Instance *>(handle);
	return self && self->loaded ? self->sim->NUM_PARTS : 0;
}

/// The save's embedded authors chain, as JSON, or "" if it carries none.
/// Owned by the instance and valid until the next load.
NGU_API const char *ngu_powder_authors(void *handle)
{
	auto *self = static_cast<Instance *>(handle);
	return self ? self->authors.c_str() : "";
}

// ---------------------------------------------------------------------------
// Control mode: the real interface, driven by hand.
//
// The Powder Toy's interface is not a thing this file reimplements. It is
// upstream's own ui::Engine and GameController, stood up without SDL and
// pumped by the caller — which means the element menu, the tools, the brush,
// the HUD and every one of two hundred elements are the genuine article rather
// than a WPF impression of them.
//
// SDL was doing exactly two jobs in upstream's loop: turning OS events into
// Engine calls, and blitting Engine's finished buffer to a window. Both are
// replaced here. Graphics itself never mentions SDL, so nothing else had to be.
// ---------------------------------------------------------------------------

/// The interface's framebuffer size, which is larger than the simulation's.
/// Zero on both when control mode is not up.
NGU_API void ngu_powder_view(void *handle, int *width, int *height)
{
    auto *self = static_cast<Instance *>(handle);
    auto up = self && self->Controlling() && ui::Engine::Ref().g;
    auto size = up ? ui::Engine::Ref().g->Size() : Vec2<int>{ 0, 0 };
    if (width)
    {
        *width = size.X;
    }
    if (height)
    {
        *height = size.Y;
    }
}

/// Hand the powder over to the player, or take it back. Returns 1 on success.
NGU_API int ngu_powder_control(void *handle, int on)
{
    auto *self = static_cast<Instance *>(handle);
    if (!self)
    {
        return 0;
    }

    try
    {
        if (!on)
        {
            if (self->controller)
            {
                // The window has to come off the engine before the controller
                // that owns it goes away, or the engine is left holding a
                // pointer into a destroyed view.
                ui::Engine::Ref().CloseWindowAndEverythingAbove(self->controller->GetView());
                self->controller.reset();
            }
            return 1;
        }

        if (self->Controlling())
        {
            return 1;
        }

        // Once per process. The engine keeps its Graphics and its window stack
        // across a control session ending, and standing it up twice would leak
        // the first one.
        if (!g_engineUp)
        {
            // Upstream's construction order out of ExplicitSingletons, which
            // is load-bearing rather than tidy.
            //
            // disableNetwork is set even though this library is built
            // http=false and its request manager is already the null one.
            // Belt and braces on the same promise: a scenario is somebody
            // else's data, and it is given nowhere to phone.
            g_requests = http::RequestManager::Create({ {}, {}, {}, true });
            g_client = std::make_unique<Client>();
            Client::Ref().Initialize();
            g_saveRenderer = std::make_unique<SaveRenderer>();
            g_favorite = std::make_unique<Favorite>();
            g_engine = std::make_unique<ui::Engine>();

            // In their voice and their colour codes: \bg is body text and \bo
            // is a keystroke, so this reads as one more paragraph of the
            // manual rather than a note stapled on beside it. ASCII only,
            // because every other line of that text is.
            hostIntroText = ByteString(
                "\n\bgIn ngu, \boright-click\bg opens ngu's own menu - that is how you stop "
                "controlling the powder, whatever tool you are holding.\n"
                "This program's own \boright-click\bg, which erases, is \boAlt+right-click\bg here.\n");

            auto &fresh = ui::Engine::Ref();
            fresh.g = new Graphics();
            fresh.Begin();
            g_engineUp = true;
        }

        auto &engine = ui::Engine::Ref();
        self->controller = std::make_unique<GameController>();
        engine.ShowWindow(self->controller->GetView());

        // Without this the interface comes up but its command interface does
        // not, and everything routed through it is quietly dead.
        self->controller->InitCommandInterface();

        // The help stays up, on purpose.
        //
        // Somebody who has just asked to control the powder is looking at two
        // hundred elements and a toolbar they have never seen, and The Powder
        // Toy already ships the summary they need: every key and every chord,
        // written by the people who chose them. Printing our own version of
        // that list would be a worse copy that goes stale on the next upstream
        // release. So it is shown as it is, with ngu's two changes appended to
        // it, and F1 puts it away exactly as the text itself says.

        // Hand over whatever is already playing, so taking control continues
        // the scenario rather than dropping the player into an empty box.
        if (!self->bytes.empty())
        {
            auto save = std::make_unique<GameSave>(self->bytes, true);
            auto file = std::make_unique<SaveFile>(ByteString(""));
            file->SetGameSave(std::move(save));
            self->controller->LoadSaveFile(std::move(file));
        }

        return 1;
    }
    catch (...)
    {
        self->controller.reset();
        return 0;
    }
}

/// Is the interface up?
NGU_API int ngu_powder_controlling(void *handle)
{
    auto *self = static_cast<Instance *>(handle);
    return self && self->Controlling() ? 1 : 0;
}

// The input surface. Coordinates are in the interface's own space — the caller
// undoes whatever scaling it did to fit the picture in a window before calling,
// because the interface is drawn at its native size and stretched, and a click
// has to land where the player saw the thing they clicked.
//
// Buttons follow SDL's numbering, which is what GameView compares against: 1
// left, 2 middle, 3 right. Note what is NOT here: any policy about which of
// those the host should send. A plain right-click belongs to ngu's own menu,
// so the host simply never forwards one, and sends 3 for whatever chord it has
// remapped the interface's right-click onto. That remap costs upstream nothing
// because it is a decision about what to forward rather than what to handle.

NGU_API void ngu_powder_mouse_move(void *handle, int x, int y)
{
    auto *self = static_cast<Instance *>(handle);
    if (self && self->Controlling())
    {
        try { ui::Engine::Ref().onMouseMove(x, y); } catch (...) {}
    }
}

NGU_API void ngu_powder_mouse_down(void *handle, int x, int y, int button)
{
    auto *self = static_cast<Instance *>(handle);
    if (self && self->Controlling())
    {
        try { ui::Engine::Ref().onMouseDown(x, y, (unsigned)button); } catch (...) {}
    }
}

NGU_API void ngu_powder_mouse_up(void *handle, int x, int y, int button)
{
    auto *self = static_cast<Instance *>(handle);
    if (self && self->Controlling())
    {
        try { ui::Engine::Ref().onMouseUp(x, y, (unsigned)button); } catch (...) {}
    }
}

NGU_API void ngu_powder_wheel(void *handle, int x, int y, int delta)
{
    auto *self = static_cast<Instance *>(handle);
    if (self && self->Controlling())
    {
        try { ui::Engine::Ref().onMouseWheel(x, y, delta); } catch (...) {}
    }
}

// Defined in NguPlatform.cpp. The interface reads the modifier state through
// GetModifiers() rather than taking it as an argument, so it has to be told
// separately from the events it is given.
void NguSetModifiers(int modifiers);

namespace
{
// SDL's modifier bits, spelled out rather than included, because this is the
// whole of what the host needs to say about them.
constexpr int ModShift = 0x0003;
constexpr int ModCtrl  = 0x00C0;
constexpr int ModAlt   = 0x0300;
} // namespace

/// Tell the interface which modifiers are held. Cheap; call it whenever they
/// might have changed rather than trying to track when they did.
NGU_API void ngu_powder_modifiers(void *handle, int shift, int ctrl, int alt)
{
    auto *self = static_cast<Instance *>(handle);
    if (self && self->Controlling())
    {
        NguSetModifiers((shift ? ModShift : 0) | (ctrl ? ModCtrl : 0) | (alt ? ModAlt : 0));
    }
}

/// Typed text, in UTF-8. Separate from keys because a key is a physical thing
/// and text is what a keyboard layout made of it — the element search box wants
/// the second, and no amount of keycode translation produces it correctly.
NGU_API void ngu_powder_text(void *handle, const char *utf8)
{
    auto *self = static_cast<Instance *>(handle);
    if (!self || !self->Controlling() || !utf8 || !*utf8)
    {
        return;
    }

    try
    {
        ui::Engine::Ref().onTextInput(ByteString(utf8).FromUtf8());
    }
    catch (...)
    {
    }
}

/// A key going down or coming up. `key` is an SDL keycode and `scan` an SDL
/// scancode; the host translates from its own before calling.
NGU_API void ngu_powder_key(void *handle, int key, int scan, int down,
    int shift, int ctrl, int alt)
{
    auto *self = static_cast<Instance *>(handle);
    if (!self || !self->Controlling())
    {
        return;
    }

    try
    {
        NguSetModifiers((shift ? ModShift : 0) | (ctrl ? ModCtrl : 0) | (alt ? ModAlt : 0));

        auto &engine = ui::Engine::Ref();
        if (down)
        {
            engine.onKeyPress(key, scan, false, shift != 0, ctrl != 0, alt != 0);
        }
        else
        {
            engine.onKeyRelease(key, scan, false, shift != 0, ctrl != 0, alt != 0);
        }
    }
    catch (...)
    {
    }
}
