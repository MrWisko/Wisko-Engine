# Audio (Wisko 1.0.0)

Wisko plays sounds with its own software mixer.
- **Sounds:** WAV files in your project, up to 64 at once.
- **In the world:** a sound can be heard from a point. It is louder near, quieter far, and panned left or right.
- **Buses:** five, each with its own volume and effects.
- **Output:** on Windows, sound goes to the default sound device. On macOS the output is prepared but not yet
  validated (see [Platforms](#platforms)).

## Sound files

- **Format:** WAV, either PCM (8, 16, 24 or 32-bit) or 32-bit float.
  - Any sample rate: it is converted to 48 kHz.
  - Mono or stereo. Files with more channels are folded into stereo.
- **Where they live:** in the project, under `Assets/Sounds`. Scripts name them by their project path, for example
  `"Assets/Sounds/door.wav"`.
- **OGG (Vorbis) and MP3** files play too, decoded by NVorbis and NLayer (MIT; see THIRD-PARTY-NOTICES.md). The
  limits are the same as for WAV.
- **Not supported:** compressed WAV (ADPCM), Opus, FLAC and AAC/M4A. They are refused with a message.
- **Memory:** a sound is decoded once on first use and kept in memory. Up to 512 MB of decoded sound is kept; the
  least recently used goes first. A sound may be up to 10 minutes long.

## Editor: the Audio panel

Open it with **ToolBench ▸ Audio**. It has two parts.

**Project sounds.** The project's WAV files are listed here.
- Click a row to choose a sound.
- Click its play button to hear it.
- **Import…** copies a WAV file into `Assets/Sounds`.
- **Stop preview** stops it.

**Selected object.**
- **Use chosen** gives the selected objects the chosen sound.
- **Remove** takes their sound away.
- **Volume** goes from 0 to 2.
- **Pitch** goes from 0.25 to 4, with 1 in the middle.
- **Range** is the distance at which the sound falls silent: 5 to 1,000 studs.
- **Loop** plays the sound again when it ends.
- **Play on Start** starts it when Play starts.
- **3D (heard from it)**: on, the sound is heard from the object; off, it sounds the same everywhere.
- **Bus** steps through Effects, Music, Ambient, UI and Master (click the left or right half).

Every change is one undo step (Ctrl+Z / Ctrl+Y). Sounds are edited in Edit Mode. An object's sound is saved in
Scene.json under `"Sound"`, and only the settings that differ from the defaults are written.

## Lua

```lua
-- A sound, flat (the same everywhere) or from a point in the world
local music = Audio.Play("Assets/Sounds/theme.wav", { Bus = "Music", Loop = true, Volume = 0.6, FadeIn = 2 })
local boom = Audio.PlayAt("Assets/Sounds/boom.wav", crate.Transform.Position, { MaxDistance = 300 })

music.Volume = 0.3        -- 0..4
music.Pitch = 1.2         -- 0.1..4 (speed and pitch)
music.Time = 30           -- jump to 30 s
music:Pause()  music:Resume()
music:Stop(1.5)           -- fade out over 1.5 s
print(boom.IsPlaying, boom.Length, boom.Path)

-- Buses: Master, Music, Effects, Ambient, UI (and your own)
Audio.SetBusVolume("Music", 0.5)        -- 0..2
Audio.SetBusMuted("Effects", true)
Audio.CreateBus("Voices")
Audio.SetBusEffect("Music", "LowPass", { Cutoff = 800 })          -- muffled (underwater, behind a door)
Audio.SetBusEffect("Effects", "Reverb", { Room = 0.8, Mix = 0.3 }) -- a hall
Audio.SetBusEffect("Effects", "Echo", { Delay = 0.25, Feedback = 0.4, Mix = 0.3 })
Audio.SetBusEffect("Music", "LowPass", nil)                        -- removed
Audio.Preload("Assets/Sounds/boom.wav")  -- decode now, no hitch at the first play

-- An object's own sound (set in the Audio panel, or here)
local car = Scene.Find("Car")
local engine = car:AddSound("Assets/Sounds/engine.wav", { Loop = true, MaxDistance = 150 })
engine:Play()
engine.Pitch = 0.8 + speed / 60   -- follows the car wherever it goes
car.Sound:Stop(0.5)
car:RemoveSound()
```

| Options for `Audio.Play` / `PlayAt` | |
|---|---|
| `Volume` | 0..4 (1 = as recorded) |
| `Pitch` | 0.1..4 |
| `Loop` | boolean |
| `Bus` | a bus name (default `"Effects"`) |
| `Position` | a Vector3: heard from there (`PlayAt` sets it) |
| `MinDistance` / `MaxDistance` | full level within MinDistance (default 10); silent beyond MaxDistance (default 200) |
| `Pan` | -1 (left) .. 1 (right) for a flat sound |
| `FadeIn` | seconds |
| `StartTime` | seconds into the sound |

**How a sound in the world is heard:**
- The listener is the camera.
- Within MinDistance the sound is at full level. Beyond it, the level falls as MinDistance / distance.
- The last tenth before MaxDistance fades to silence.
- Panning follows where the sound is to the camera's right.
- A stereo file placed in the world is heard from one point.

**Errors** name what was wrong:
- a missing file;
- a path outside the project;
- a format Wisko does not play (FLAC, Opus, AAC);
- an unknown option, bus or effect;
- a non-finite number;
- a read-only member (`IsPlaying`, `Length`, `Bus`, `Path`).

**Limits:**
- 64 sounds at once. Past that, the quietest sound that is not looping makes room.
- 32 buses.

**When Play stops:** every sound stops and the buses go back to their defaults: volume 1, unmuted, no effects. Buses
made by scripts go.

## Mixer details

| | |
|---|---|
| Format | 48 kHz, stereo, 32-bit float inside; the Windows device gets 16-bit |
| Latency (Windows) | 4 blocks of 512 frames queued, about 43 ms |
| Pitch | linear interpolation, playback speed (pitch and tempo change together) |
| Panning | equal power, centre unchanged |
| Effects | LowPass / HighPass: 12 dB/octave biquad. Echo: up to 2 s, feedback up to 0.95. Reverb: 4 comb + 2 all-pass filters per channel |
| Output limiter | transparent below about 0.5; never past ±1 (soft) |

## Platforms

| | Windows | macOS |
|---|---|---|
| Mixer, Lua, editor | yes | yes (same code) |
| Sound device | waveOut (winmm, part of Windows) | AudioQueue: written, **not yet validated**. Off unless `WISKO_AUDIO_MACOS=on`; without it Play is silent and everything else works |
| No sound device | plays silently (logged) | plays silently |
