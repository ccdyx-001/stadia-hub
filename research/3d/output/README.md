# Stadia Hub · Google Stadia Controller 3D model ("Clearly White")

A procedural, game-ready reconstruction of the Google Stadia Controller authored in
[Sculta-Pipe](https://github.com/wrong-nebula/sculta) 0.4.7 (`sculta-3d`).
It was built as a modelling research prototype for **Stadia Hub**; nothing in `research/` is wired
into the app except the one GLB copied to `src/StadiaHub.Web/public/models/`.

| Deliverable | Path |
|---|---|
| **Combined GLB (use this)** | [`output/stadia-controller.glb`](output/stadia-controller.glb) — 1,410,112 bytes |
| Sculta source (self-contained) | [`stadia_controller.sculta`](stadia_controller.sculta) / [`output/stadia_controller.sculta`](output/stadia_controller.sculta) |
| Studio renders | [`output/renders/`](output/renders/) — `hero_iso.png`, `top.png`, `front.png`, `back.png`, `right.png`, `quad.png`, `hero_sheet.png` |
| Chinese research report | [`REPORT.md`](REPORT.md) (also in `output/`) |
| Reference images & licences | [`SOURCES.md`](SOURCES.md), [`references/`](references/) |
| GLB structure / pivots dump | [`output/glb_validation.json`](output/glb_validation.json) |
| Lint + native inspect | [`output/lint.json`](output/lint.json), [`output/inspect_native.txt`](output/inspect_native.txt) |

> Preview the look quickly: [`output/renders/hero_sheet.png`](output/renders/hero_sheet.png).
> App copy (per lead request): `src/StadiaHub.Web/public/models/stadia-controller.glb`.

## Rebuild (exact commands)

Run from `research\3d` (Windows, PowerShell 7):

```powershell
# 1) one-shot rebuild: GLB + renders + validation + contact sheet + docs copy
pwsh -File scripts\build.ps1
# ...or force the npm/npx route (downloads sculta-3d@0.4.7; verified: 19 s cold)
pwsh -File scripts\build.ps1 -UseNpx
# ...optionally also copy the GLB to the web app public/models folder
pwsh -File scripts\build.ps1 -CopyToApp
```

Manual minimum (no helper scripts, exactly the command that produces the GLB + hero render):

```powershell
npx -y sculta-3d eval --strict --scene --out output\stadia-controller.glb --render output\renders\hero_iso.png --view iso --size 1400 stadia_controller.sculta

# or with the vendored npm tarball extracted under upstream\package:
node upstream\package\bin\sculta.mjs eval --strict --scene --out output\stadia-controller.glb --render output\renders\hero_iso.png --view iso --size 1400 stadia_controller.sculta
```

Requirements: Node.js >= 18 (v24.15.0 tested) for sculta; Python 3 + Pillow only for the optional
contact sheet; Python 3 (stdlib only) for `validate_glb.py`. No Rust toolchain is needed.
`upstream\package` (npm tarball) and `upstream\sculta-native` (Windows release) are already vendored.

Regenerating the `.sculta` from its generator (optional; needs Python + numpy/opencv/shapely):

```powershell
python scripts\extract_icons.py   # traces the 5 icons from references\derived\_zoom_*.png
python scripts\gen_assets.py      # writes scratch\assets.json (all numeric geometry)
python scripts\make_sculta.py     # writes stadia_controller.sculta
```

## Axes, scale, layout

- **glTF is right-handed, Y-up, metres**; 1 model mm = 0.001 m. Model is authored in sculta mm, Z-up;
  export converts `gltf = (x, z, -y) * 0.001`.
- **+Y** = up / top face. **+Z** = toward the player (notch, headphone jack, grip tips).
  **−Z** = far top edge (USB-C, Btn_LB/RB, Trigger_L/R). **+X** = controller right (B, Stick_R);
  **−X** = controller left (X, Btn_Dpad, Stick_L).
- Bounding box (glTF): X `−0.0823 … +0.0823`, Y `−0.0298 … +0.0289`, Z `−0.0582 … +0.0574` m.
  Body itself is 164.2 × 108.7 mm and 56.7 mm tall; triggers add the −Z depth to 115.6 mm total.
  Overall: **164.5 × 115.6 × 58.7 mm** (official spec 163 × 105 × 65 mm — see REPORT §6).
- Face plane after the lattice droop: `z_top(y) = 0.31270*y + 11.88651` mm (17.36° tilt); every
  face control is rotated 17.36° about X so it sits flush with that plane.

## Node map (stable IDs; verified in the exported GLB)

`scene.getObjectByName(...)` works with every name below. 84 nodes = 70 mesh nodes + 14 group nodes.

| Logical input | Node | Type | Pivot (sculta mm; glTF m = (x, z, −y)/1000) | children / notes |
|---|---|---|---|---|
| A / B / X / Y | `Btn_A`, `Btn_B`, `Btn_X`, `Btn_Y` | group | A(49,13.2,16.01) B(60,24.2,19.45) X(38,24.2,19.45) Y(49,35.2,22.89) | `Btn_*_Cap`, `Btn_*_Label` |
| D-pad | `Btn_Dpad` | group | (−49.0,24.8,19.64) | `Dpad_Up`, `Dpad_Down`, `Dpad_Left`, `Dpad_Right`, `Dpad_Center` (quarter-cross meshes + hub) |
| Shoulders | `Btn_LB`, `Btn_RB` | group | (∓49.24,46.05,17.78) | `Btn_L*_Body` (sweep), `_EndA`, `_EndB` (spherical ends) |
| Triggers | `Trigger_L`, `Trigger_R` | mesh | (∓53.2,43.5,9.5) — node origin is the hinge | rotate the node about local X; geometry already tilted 20° |
| Options `…` | `Btn_Back` | group | (−20.6,38.6,23.96) | `Btn_Back_Cap`, `Option_Dot_1..3` |
| Menu `≡` | `Btn_Start` | group | (+20.6,38.6,23.96) | `Btn_Start_Cap`, `Menu_Bar_1..3` |
| Stadia logo | `Btn_Guide` | group | (0,1.2,12.26) | `Btn_Guide_Cap`, `Btn_Guide_Logo` |
| Capture | `Btn_Capture` | group | (+12.6,27.2,20.39) | `Btn_*_Cap`, `Capture_Bracket_1..4` |
| Assistant | `Btn_Assistant` | group | (−12.6,27.2,20.39) | `Btn_*_Cap`, `Assistant_Dot_1..4` |
| Left / right stick | `Stick_L`, `Stick_R` | group | (∓29.4,3.4,12.95) — base centre on the face | `Stick_*_Cap`, `Stick_*_Trim` |
| Shell | `Body` | mesh | origin | 8,426 verts / 16,848 faces; 17 lofted slices + lattice FFD |
| Parting line | `Body_Seam` | mesh | origin | thin dark band around the shell |
| Static trims | `StickRing_L/R` (orange boot), `StickBezel_L/R` (white lip), `StickWell_L/R` (dark base), `Dpad_Gasket`, `Gasket_Btn_*`, `Gasket_Guide`, `USBC_Trim`, `USBC_Port`, `USBC_Tongue`, `Headphone_Jack_Ring`, `Headphone_Jack_Core`, `Mic_Hole`, `Status_LED` | mesh | origin | decorative/static; never move with controls |

**Pivot rules**

- Animate the **group** nodes for buttons, D-pad, sticks and bumpers (`position.y -= …` for a press,
  `rotation.x/z` for tilt). Groups have no baked rotation, so local axes = glTF world axes.
- For groups, children carry a local translation that cancels the parent pivot (their geometry is in
  authored world coordinates). **Do not rotate children individually** — `Dpad_*` and `Stick_*_Cap`
  orbit the world origin if you rotate the child node; rotate `Btn_Dpad` / `Stick_L` / `Stick_R`.
- `Trigger_L` / `Trigger_R` are single mesh nodes whose origin **is** the hinge: rotate the node
  itself about its local X. Negative X rotation (`rotation.x = −θ`) swings the lower tip toward the
  body/player (+Z); use θ ≈ 0–0.21 rad (12°). Verify the sign against your input convention.
- Presses: `group.position.y -= 0.0006…0.0010` m; reset on release. For D-pad use a small tilt of
  `Btn_Dpad` (±0.05–0.08 rad about X for up/down and Z for left/right) and/or recolour the individual
  `Dpad_*` child meshes; the child names are separate so directional highlighting works.
- Sticks: tilt `Stick_L/R` about local X (push toward player = +Z, `rotation.x = +0.35*stickY`) and
  local Z (push right = +X, `rotation.z = −0.35*stickX`); ±20° max is safe. Add a few tenths of a mm
  down-translation for L3/R3 click.
- LED: `Status_LED` uses material `led` (`emissiveFactor` + `KHR_materials_emissive_strength` 2.4);
  pulse `material.emissiveIntensity` in Three.js to show status.

Input → node mapping is also tabulated in [REPORT.md](REPORT.md) §4.

## Model facts

- 70 watertight parts, **WT=ok NM=0 B=0** on every part (`sculta eval --strict`); 65,612 triangles,
  39,498 glTF vertices, 14 PBR materials, 70 primitives, 84 nodes, 1.41 MB.
- No textures, no UVs, no skinning, no baked animation; 2 optical-style extras only (`led` emission).
- Deterministic lint: `clean=false`; findings are 86 × `PART_INTERSECTION` (icons embedded in button
  caps, caps seated into the shell, rings/gaskets overlapping — all intentional) and 1 × `THIN_WALL`
  on the cosmetic 0.6 mm `Body_Seam`. No boolean operations are used in the script, so
  `boolean_approximate=false`. Details in [REPORT.md](REPORT.md) §5.
- sculta 0.4.7 (npm `sculta-3d@0.4.7`, GPL-3.0-or-later). See [REPORT.md](REPORT.md) §2, §7.
- Reference images: open-licensed/flagship references in [`references/`](references/) — see
  [`SOURCES.md`](SOURCES.md). Reference pictures are **not** embedded; this directory is not for
  redistribution except the CC0/CC-BY-SA items with attribution.

## Known gaps (short list)

Not a scan; proportions came from photos and the CC0 exploded view. D-pad is a 4-quadrant cross with
a centre hub (to expose `Dpad_Up/Down/Left/Right` IDs) rather than one moulded cross; triggers are
simplified paddle lofts without a finger concavity; bumpers are a short shoulder arc; there is no
underside battery-door/serial detail, no top-face micro-dome, no real cut-outs (dark gaskets + wells
fake the recesses), and the icons/Stadia S are contour-traced approximations. See REPORT §6.
