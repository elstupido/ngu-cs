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
// singleton has to exist before any save with gravity loads. Prefs is
// read-only here — nothing in this library ever Sets one — so no powder.pref
// is written next to the host application.
std::unique_ptr<GlobalPrefs> g_prefs;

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
		std::vector<char> bytes(
			reinterpret_cast<const char *>(data),
			reinterpret_cast<const char *>(data) + length);

		// wantAuthors: keep the provenance chain the format carries.
		auto save = std::make_unique<GameSave>(bytes, true);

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

		self->loaded = true;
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
