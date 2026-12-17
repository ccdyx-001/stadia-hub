# Stadia Hub · Google Stadia Controller 3D 模型研究报告

> 日期：2026-12-17（Asia/Shanghai） · 工作范围：`D:\Desktop\examples\手柄\stadia-hub\research\3d\`
> 交付入口：[`output/stadia-controller.glb`](output/stadia-controller.glb)（1,410,112 bytes） · 源文件 [`stadia_controller.sculta`](stadia_controller.sculta) · 渲染 [`output/renders/`](output/renders/) · 构建脚本 [`scripts/build.ps1`](scripts/build.ps1)
> 参考图与许可：[`SOURCES.md`](SOURCES.md) · 上手/节点速查：[`README.md`](README.md)

---

## 0. 结论摘要

| 项 | 结果 |
|---|---|
| 参考图 | 3dmodels.org 目标页被 `HTTP 403 Security check` 拦截，**未取得**；改用等价开放来源：Wikimedia Commons（CC0 爆炸图/照片 + CC BY-SA 2.0 实拍 5 张）、Sketchfab（Free Standard 扫描缩略图，下载端点 401；Editorial 渲染缩略图）、以及 9to5Google / The Verge / Android Authority / Tom's Guide / TurboSquid / iFixit 等**仅作本地参考**的编辑图片。共 18 张参考存于 `references/`。 |
| sculta | **成功运行 0.4.7**：npm `sculta-3d@0.4.7`（WASM，本地 tarball + `npx -y sculta-3d` 均验证）与 Windows 原生 release `sculta.exe 0.4.7`（`inspect` 可用）。无 Rust 工具链，未从源码编译。 |
| 建模 | 纯程序化 Sculta-Pipe：17 层放样外壳 + 三线性 lattice 下垂/抬面；旋成按钮/摇杆；4 象限 D-pad 十字；枕形放样扳机；沿肩线扫掠肩键；cv2 轮廓描摹的 5 个图标 + `text3d` 的 ABXY 字母；共 **70 个水密部件**。 |
| 产物 | **1 个合并 GLB**：84 节点（70 网格 + 14 组）、14 个 PBR 材质、39,498 顶点、**65,612 三角形**、1.41 MB；包围盒 164.5 × 115.6 × 58.7 mm。`WT=ok NM=0` 全部 70 件；严格 `--strict` 通过。 |
| 运行时 | 需求节点全部存在：`Body`、`Btn_A/B/X/Y`、`Btn_Dpad`→`Dpad_Up/Down/Left/Right`(+`Dpad_Center`)、`Btn_LB/RB`、`Trigger_L/R`、`Btn_Back/Start/Guide/Capture/Assistant`、`Stick_L/R`；每个控制为独立节点/组并带 pivot，姿态/输入映射见 §4。 |
| 应用侧 | 已按 lead 指示复制一份到 `src\StadiaHub.Web\public\models\stadia-controller.glb`（1,410,112 bytes，与应用源无其它改动）。 |
| 已知不足 | 非扫描重建，比例来自照片读数；D-pad 为满足四方向 ID 拆成 4 象限 + 中心碗；扳机/肩键简化；无底壳电池盖/螺丝/文字细节；图标为照片描摹近似；`lint` 有 86 处有意嵌合 + 1 处薄缝警告（详见 §5、§6）。 |

---

## 1. 参考来源的获取

### 1.1 用户指定页面（3dmodels.org）

- 目标 URL：<https://3dmodels.org/zh/3d-models/google-stadia-controller/>
- 尝试：`Invoke-WebRequest` 超时/SSL 失败 → 改用浏览器 UA + `Accept`/`Accept-Language` 的 curl（`--compressed`）→ **HTTP 403**，返回 `Security check - 3DModels` 验证页（353,281 bytes，已留档 `references/_working/_page_3dmodels.html`）。`web_fetch` 同样失败。
- 没有尝试绕过人机验证。通过搜索索引确认：该商品是 `h3dA214487`、$40 的付费商业模型（360 预览 `?id=214487`，卖点是"按原始尺寸、主要部件独立"）。因此**不把 3dmodels.org 的模型/贴图作为资产**，只把它当作"要参考的产品对象"。
- 结论：**"找参考图"通过等价开放来源完成**；3dmodels 页面本身无法访问。

### 1.2 实际采用（详见 [`SOURCES.md`](SOURCES.md)）

1. **CC0（可自由使用）**
   - `cc0_exploded_zerforschung_1280.png`：zerforschung.org 的 Stadia Controller 爆炸图（Wikimedia Commons 2518×2999 原图的 1280 版）。同时看到顶壳、按键布局、摇杆井、橙色摇杆套、扳机/肩键/电池仓的内部相对位置 —— 是**布局与外形的主依据**。
   - `cc0_front_ubahnverleih_1280.jpg`：Clearly White 3/4 实物照片（Commons）。
2. **CC BY-SA 2.0（已署名，5 张）**：Simon Waldherr 的 Stadia Controller 组图（5 个角度，白/蓝机身、俯斜视、顶边/肩部）。
3. **Sketchfab**
   - KaoruBoy《Google Stadia Controller 3D Scan》：Free Standard、可下载、38,365 faces；但 `/v3/models/{uid}/download` 返回 **401**（需要登录），**未取得扫描网格**，仅把 1920×1080 缩略图当参考。
   - Paul Chambers 的 Clearly White / Just Black / Wasabi / Founders Edition：Editorial，仅参考 Founders 渲染的材质/配色/Logo 观感。
4. **编辑类照片（仅本地参考，不随项目发布）**：9to5Google 正俯视白手柄（**布局测量主依据**，2500×1250）、9to5Google/Google 官方按键标注图、The Verge Just Black 俯视、Android Authority 背面侧拍（肩键/扳机/ USB-C 相对高度）、Tom's Guide 侧面（L2 扳机轮廓与分模线）、TurboSquid 背面渲染（扳机/肩键比例）、marc.tv USB-C 顶边实拍、iFixit 背面（无扳机状态；CC BY-NC-SA 3.0）。
5. **图标**：Stadia S、Assistant 四点、Capture 括号、Options 三点、Menu 三横线由 `editorial_9to5google_topdown.jpg` 放大裁切（`references/derived/_zoom_*.png`）后阈值轮廓 + `cv2.approxPolyDP` 提取，再缩放到我们的按钮直径。**GLB 无任何贴图**，图标全部是几何体。尝试过 Commons 的 PD `Stadia logo.svg`（公有领域），但 `upload.wikimedia.org` 对该文件持续 429，未取到；因此不是官方矢量字体/图标。

### 1.3 访问过程中的网络现象（未修改任何代理设置）

- `3dmodels.org`：403 验证页；`web_fetch` 失败。
- Wikimedia：`commons.wikimedia.org` API 第一次 429、稍后 200；`upload.wikimedia.org` 直链大量 429；**改用 `thumb.wikimedia.org` 的缩略图域名 200**（这招有效）。
- Sketchfab API 200；下载端点 401；媒体缩略图（media.sketchfab.com）200。
- GitHub：起初 `git ls-remote` / clone 挂起 >120 s、`api.github.com` 403、`github.com` 连接多次超时；`raw.githubusercontent.com` 时好时坏。Windows release zip（4,034,554 bytes）分 5 次、用 `curl -C -` 断点续传才完成（中间一次超时只到 1.67 MB / 4.03 MB）。**成功路径**：npm registry（一直可用）+ GitHub raw + release 断点续传。
- `npx -y sculta-3d version` 冷启动约 19.4 s 成功输出 `sculta 0.4.7`（之后有缓存）。Bing 图片搜索可用来定位上述编辑图 CDN；由于网络间断，多次重试是必要的。

---

## 2. sculta：版本、安装路线与实测限制

### 2.1 版本与来源

| 来源 | 证据 |
|---|---|
| npm registry `sculta-3d` | `dist-tags.latest = 0.4.7`；`license: GPL-3.0-or-later`；`bin`: `sculta`/`sculta-3d`/`sculta-mcp`；tarball 827,314 bytes，**SHA-256 `744818bc…ca38ce7`**；解包 36 个文件（含 `SKILL.md`、`README.md`、`docs/`、`llms.txt`、`wasm/sculta.wasm`）。2026-12-14 发布。包解压在 `upstream/package/`。 |
| GitHub release `v0.4.7/sculta-windows-x86_64.zip` | 4,034,554 bytes，**SHA-256 `e3219806…eb30eea`**；解压到 `upstream/sculta-native/`：`sculta.exe`（4,738,560 B）、`sculta-mcp.exe`；`sculta.exe version` → `sculta 0.4.7`。 |
| 源码编译 | 环境无 `cargo`/`rustc`，未走源码编译；README/`docs/agent-setup.md` 已审阅。 |

已阅读的权威文档（包内）：`SKILL.md`、`README.md`、`docs/reference/cli.md`、`docs/reference/language-and-formats.md`、`AGENTS.md`、`llms.txt`，并实跑 `sculta spec` 与 `--topic scene|curves|deform|uv|remesh`。

### 2.2 三条调用路线（均已验证）

```powershell
# A. 零安装 npx（WASM；本机冷启动 19.4s 后成功）
npx -y sculta-3d version

# B. 本地 npm tarball（构建脚本默认；不需要联网）
node upstream\package\bin\sculta.mjs eval --strict --scene --out ... stadia_controller.sculta

# C. 原生 Windows release（快；仅它为 inspect 提供支持）
upstream\sculta-native\sculta.exe version
upstream\sculta-native\sculta.exe inspect --unit mm output\stadia-controller.glb
```

### 2.3 实测到的语法/能力限制（及我们的应对）

| 观察 | 影响 / 应对 |
|---|---|
| `--scene` 才能导出/渲染全部命名部件；不加只导出最后修改的部件 | 全部构建命令都带 `--scene`；`--out`、`--render` 分开多次调用（WASM 无 `--camera`） |
| `bevel(vertical/top_rim/bottom_rim, w, segs)` 宽度会被**最短边**截断：186 点轮廓上 7/11 mm 被压到 **3.4216 mm**（警告 `bevel: width=7 clamped to 3.4216`） | 不能靠 bevel 做 7–11 mm 的壳体圆角；改为**17 层水平放样**（逐层内缩 0–10 mm） |
| `subsurf(levels=1)` 在带 bevel 的壳体上出现折痕/肋状阴影 | 放弃 subsurf，改放样分层 + 大 `smooth()` 角（壳体 `smooth(58)`） |
| `deform("lattice", corners=[8点])` 顺序为 **(x,y,z) bit 序：000,100,010,110,001,101,011,111**；我起初按 z 优先填错 → `self-intersecting surface` 严格报错 | 按 `x 快、y 次、z 慢` 重排后通过；见 §3.2 数值 |
| `rot(rx>0)` 把 +Y 抬起、−Y 下压（绕 X 右手定则）；变换绕当前原点，顺序必须是 **本地偏移 → rot → move** | 顶面按钮统一 `rot(17.36°,0,0)` 后移到 `(x, y, z_top(y))` |
| `text3d("A", height=5)` 实际字高 ≈4.97 mm，居中于原点；`"..."` 的包围盒**不居中** | 用 `height=4.2, depth=0.36` 的 A/B/X/Y；省略号改用 3 个 `cyl`，菜单用 3 条胶囊多边形 |
| `mirror(x)` 以 X=0 镜像；`pipe` 无 axis 参数但可 `rot(90,0,0)` 转向 Y；`extrude2d` 支持 `holes` | 耳机孔/麦克风用 pipe/cyl 旋转；分模线用带 hole 的 extrude2d 环带；对称件直接由生成器出左右两份 |
| `sweep(profile, path, scale_end)`：对近水平路径，profile 的 local x≈水平法向、local y≈竖直；端部是平盖；路径点少会明显折线 | 肩键用 5 点肩线 + 圆角矩形 profile + 两端 `sphere` 封头 + `smooth(58)`（因此是短弓形肩键） |
| `group(name, members, pivot=(x,y,z))` 导出为 glTF 组节点并带平移；`part | pivot((x,y,z))` 导出 mesh 节点平移（mesh 变为相对 pivot 的局部坐标） | 14 个组 + 2 个 Trigger mesh 使用 pivot；**组内 children 的局部平移会抵消父 pivot**（详见 §4.4） |
| WASM 版**没有 `inspect`**；原生版有；WASM 的 `eval --json` 给出每个 part 的 V/F/WT/NM/体积/包围盒/tags | 验证用 `eval --strict --json` + 原生 `inspect`；`inspect` 输出存在 `output/inspect_native.txt` |
| `lint --json` 的告警在 **`findings`** 字段（不是 `warnings`）；`clean` 因 PART_INTERSECTION 为 false | 保存 `output/lint.json`；解释见 §5.2 |
| GLB 导出：mm→m、Z-up→Y-up、PBR 因子（sRGB→linear）、n=`smooth` 角自动法线；**无**骨架/动画/相机/灯光；默认不生成 UV/贴图 | 运行时只做节点变换；如需纹理需要后续 `unwrap/load` 或外部工具；本模型不含动画 |
| 顶点数：GLB 39,498 vs 原生 inspect 32,996 | GLB 按法线/材质拆点；原生 inspect 会焊接。两者三角形一致 65,612 |
| `--strict` 会拒绝自相交/布尔扰动；`SCULTA_BOOLEAN_APPROXIMATE` 在本次构建为 false | 本模型**没有用任何布尔运算**（无 cut/add/intersect），全是放样/旋成/扫掠/拉伸/组合节点 |

### 2.4 最终采用的建模技术

- `loft`（17 层壳体、9 层 D-pad 臂、9 层扳机枕形、13 层早期扳机方案弃用）
- `revolve`（ABXY、Guide、Assistant/Capture、摇杆帽、D-pad 中心碗）
- `sweep`（肩键圆角矩形沿肩线）+ `sphere`（肩键封头）
- `extrude2d`（分模线环带、胶囊按钮、图标、Capture 括号、Menu 横条、USB-C 件）+ `bevel`（仅用于胶囊按钮，1.0/0.45 mm 安全宽度）
- `torus`（摇杆橙色胶套、白色围圈、摇杆帽压边）、`pipe`（按钮暗缝环、耳机孔）、`cyl`（小按钮图标点、麦克风孔、LED、井底）
- `text3d`（A/B/X/Y 字）、`mirror` 未用（左右由生成器直出）
- `deform("lattice")`（壳体垂坠/抬头）、`smooth(angle)` 逐件平滑；`pivot` / `group` 输出节点。

---

## 3. 建模方法与几何参数

### 3.1 坐标、尺寸、参考标定

- Sculta：mm、Z-up；**glTF 导出：米、Y-up**，`gltf = (x, z, −y) × 0.001`。
- 顶视平面：X 左右（+ 为右），+Y 为远离玩家的顶边，−Y 为朝向玩家的缺口/握把端；+Z 为顶面法向。
- 用 9to5Google 正俯视照片标定：整体宽 163 mm ↔ 约 1810 px（≈11.1 px/mm）；轮廓控制点由该图 + CC0 爆炸图 + 多角度实拍对照手工定出；按键间距/大小按照片读数后取整并略放大 5–10% 以利低分辨率识别。
- 成品总包围盒（sculta mm）：X `[−82.27, 82.27]`、Y `[−57.38, 58.24]`、Z `[−29.79, 28.87]` → **164.54 × 115.62 × 58.66 mm**。
  - 壳体（Body）：164.18 × 108.73 × 56.73 mm（宽×深×高），体积 359,039.5 mm³。
  - 官方标称 163 × 105 × 65 mm（Google 支持页）；本模型宽 +1.5 mm、深 +10.6 mm（扳机/肩键后凸 + 外形取点）、高 −6.3 mm（壳体垂降较保守），见 §6。
- 顶面在 lattice 后为**斜平面**：`z_top(y) = 0.31270·y + 11.88651` mm，倾角 **17.36°**；按钮/摇杆围绕各自面心 `rot(17.36°,0,0)`，底面贴合该斜面。
- 底面：`z_bot(y) = 0.2207·y − 19.37` mm 左右（由 lattice zmin 决定）；壳体厚 34 mm（顶边）→ 约 30 mm（中部）→ 24 mm（握把端）。

### 3.2 壳体（`Body`）——放样 + FFD

1. **顶视轮廓**：右半 32 个控制点 → 闭合 Catmull-Rom（每段 2 采样）→ **124 点**；镜像后 Y 范围 −57.20 … 51.53，X ±82.09，最大宽度在 y≈−29（grip 上段），底端 y=−57.2，中心缺口顶 y≈−5.0。轮廓点见 `scripts/gen_outline.py` 与源文件 `body_slices`。
2. **17 层水平放样**（z, 向内偏移 mm）：`(−18,10.0) (−16.5,7.4) (−14.2,4.8) (−11.5,2.6) (−8.5,1.0) (−5.5,0.2) (−1,0) (6,0) (11,0.15) (14.5,0.35) (17.5,0.65) (20,1.05) (22,1.6) (23.6,2.05) (24.9,2.55) (25.6,3.0) (26,3.4)`。偏移用顶点法线 + miter 修正，生成时检查无自交（最小边 0.79 mm，仍水密）。
   - 底部圆角 ≈10 mm（下沉 12.5 mm 高度）；顶部肩部圆角约 3.4 mm 内缩（顶面到 z=17.5 之间），底部更圆、顶部更平 —— 与实拍"顶面近水平、下缘圆润"一致。
3. **三线性 lattice**（输入 bbox x ±82.09、y −57.2…51.53、z −18…26）目标角点：
   - zmin：y=−57.2 → −32；y=51.53 → −8；
   - zmax：y=−57.2 → −6；y=51.53 → **+28**。
   - 结果：顶面从顶边 +28 向握把端降到 −6（总垂距 34 mm），底面从 −8 降到 −32；握把厚度 26 mm；总体 60 mm 高（加圆角后实测 56.7）。
   - 这是"lattice 用错角点顺序会自交"的修复版；通过 `--strict`。
4. **分模线 `Body_Seam`**：用同一轮廓生成环形带（外偏移 −0.18 mm，内偏移 0.80 mm），z 预变形 `−5.28…−4.68`（0.6 mm 高），使用单独按 lattice 函数算出的 8 个角点做同样 FFD；带 0.18 mm 外凸，颜色 `seam`（中灰 0.16）不再是粗黑条。它是装饰薄带 → lint `THIN_WALL`。
5. 壳体面数：8,426 verts / 16,848 faces（含 17 层 loft 的三角化），是总面数的 25.7%。全模型 65,612 tri。

### 3.3 面控件布局（sculta mm；z 为 `z_top(y)` 面高）

| 控件 | 中心 (x,y) | 局部面高 z | 尺寸/型 | 备注 |
|---|---|---|---|---|
| D-pad | (−49.0, 24.8) | 19.64 | 十字 29.8×29.8，臂宽 11.2，高 6.0 | 4 象限 mesh + 中心碗；`Dpad_Gasket` 十字暗垫 |
| A | (49.0, 13.2) | 16.01 | Ø11.8，顶 +3.10→3.32 | 钻石半径 11.0；字母高 4.2 |
| B | (60.0, 24.2) | 19.45 | 同上 | 靠近右边缘约 0.7 mm 安全距 |
| X | (38.0, 24.2) | 19.45 | 同上 | |
| Y | (49.0, 35.2) | 22.89 | 同上 | 靠近上肩圆角约 0.8 mm |
| Guide (Stadia) | (0, 1.2) | 12.26 | Ø13.8，顶 +3.22→3.46 | 淡灰金属感；S 图标 7.6×4.9 描摹 |
| Assistant | (−12.6, 27.2) | 20.39 | Ø8.8，顶 +2.64 | 4 点图标 |
| Capture | (+12.6, 27.2) | 20.39 | Ø8.8，顶 +2.64 | 4 括号图标 |
| Back / Options `…` | (−20.6, 38.6) | 23.96 | 胶囊 12.4×6.6，顶 +2.55 | 3 圆点 |
| Start / Menu `≡` | (+20.6, 38.6) | 23.96 | 胶囊 12.4×6.6，顶 +2.55 | 3 横条 |
| Stick L / R | (∓29.4, 3.4) | 12.95 | 帽 Ø23.7；顶 +14.25 | 橙色环 R10.35 r2.30；白圈 R13.15 r0.95；底座黑盘 r8.5；帽上压边环 |
| Trigger L / R | 面心 (±53.2, 48.0, −3.5) | — | 31.9×35.8×12.5；20° 倾 | 枕形放样盾片；z −21.4…14.4；pivot (∓53.2,43.5,9.5) |
| Bumper LB / RB | 肩线 (−41.24,49.32)→(−56.87,41.25) | — | 9×10.8 圆角矩形截面 + Ø8.9 球端（r4.45） | 沿轮廓外偏 0.4 mm；z=z_top(y)−8.5；pivot 中点 (∓49.24,46.05,17.78) |
| USB-C | (0, 51.22, 10.2) | — | 外框 10.6×4.7×0.9；口 9.2×3.35；舌片 5.8×0.62 | 朝 +Y 的顶边后壁；`USBC_Trim/Port/Tongue` |
| Headphone jack | (0, −5.0, 4.6) | — | 外环 r3.2/内 r2.05，长 2.0 | 缺口顶壁朝 −Y；`Headphone_Jack_Ring/Core`；下方 `Mic_Hole` r0.62 @ (0,−4.86,0.9) |
| Status LED | (9.3, 2.4) | 12.64 | Ø1.7 | 自发光 `led`（KHR_materials_emissive_strength 2.4） |

所有控件都用 17.36° 倾斜贴合顶面；按钮剖面含圆顶/浅碟，底裙下潜 1.6–1.8 mm 进入壳体避免悬浮。

### 3.4 各部件做法

- **ABXY / Guide / Assistant / Capture**：`revolve` 生成带圆角、浅球冠的按钮帽（48/56/44 段）；外围 `pipe` 暗缝环（Gasket_Btn_*）嵌在表面；文字 `text3d` / 图标 `extrude2d` 先放到帽顶再一起旋转/平移。ABXY 字母深 0.36 mm，略高于球冠；图标深 0.32–0.46 mm，嵌入帽顶 0.05–0.25 mm。
- **Options/Menu**：胶囊轮廓 `extrude2d(-1.6..2.55)` + `bevel(top_rim, 1.0, segs=3)` + `bevel(bottom_rim,0.45,segs=2)`；暗垫为带 hole 的胶囊环。三点/三线用 `legend` 材质。
- **D-pad**：用 shapely 把十字（横/竖圆头胶囊的并集，臂宽 11.2、总长 29.8）沿两条对角线切成 **4 个象限片**（Up/Down/Left/Right）。每片再以原点为中心做 9 层缩放放样：`(z,scale) = (−1.3,.90) (−.7,.975) (0,1) (2.8,1) (4.0,.99) (4.85,.955) (5.5,.895) (5.85,.80) (6.0,.66)`。**缩放中心在十字中心**，所以相邻片的对角分缝在各层保持共线，四片在视觉上拼成一个连续圆润的十字；中心用 `Dpad_Center` 小碗（半径 4.25，上缘 6.3、中心 5.62）遮住汇合缝。`Dpad_Gasket` 是 1.065× 十字暗垫。
  - 这是为了同时满足"看起来是 D-pad" + "`Dpad_Up/Down/Left/Right` 是独立节点"的折中；分缝是从中心到内凹角的小斜线（可见，但很自然）。
- **摇杆**：旋成"蘑菇"帽 + 锥形杆（底部起点 0.8 mm 在面内，帽顶 14.25 mm）；帽顶为内凹碟（r=0 时 13.4，外缘 11.55@11.8 → 11.85@10.4），橙色环为 `torus` 半埋（中心 z=−0.35，顶 1.95），白围圈 `torus`（顶 0.73），井底暗盘 `cyl(8.5,1.2)`；帽缘 `torus(10.55,0.62)` 作压边。Group pivot=(±29.4,3.4,12.95)，即面心。
- **扳机**：先按侧面参考（Tom's Guide 等）勾勒**盾形/圆角梯形**平面轮廓（宽 31.9、高 37.6），沿厚度方向做 9 层枕形放样（12.5 mm 厚）；再进行 `rot(90,0,0)` 把平面翻到 XZ、再 `rot(20°,0,0)` 让下端向 +Y 后凸；中心 (∓53.2, 48, −3.5)。pivot 在顶端铰链 (∓53.2, 43.5, 9.5)。相比第一版椭球"气球"更接近参考的宽面拨片。
- **肩键**：轮廓取肩部外偏 0.4 mm 的一段（x −41.2…−56.9，y 49.3…41.3），z 取 `z_top(y) − 8.5`，使肩键顶面在顶面下约 2–3 mm；截面为 9×10.8 圆角矩形（角半径 2.1），`sweep` 沿 5 点路径，`scale_end=0.94`，两端 `sphere(4.45)` 封头（`_EndA` 近中、`_EndB` 靠外角）。顶视可见黑弧约 x −61…−36 —— 与 9to5 俯视照片的黑色弧带位置/大小接近。
- **端口**：USB-C 在 +Y 顶边中心（三件：金属框、黑口、舌片）；耳机孔在缺口顶壁 (0,−5,4.6) 面向 −Y（环 + 黑芯），下有小圆麦孔；`Status_LED` 在 Guide 右侧面。
- **材质**（14 个，sculta sRGB 入参；GLB 存 linear 因子）：`shell_white` (0.95,0.955,0.962 @r0.44) · `shell_bezel` (0.84,0.85,0.862) · `rubber_black` (0.042,0.045,0.05 @r0.46) · `rubber_matte` (0.052,0.055,0.06 @r0.66) · `rubber_trim` (0.085,0.088,0.095) · `stadia_orange` (0.93,0.265,0.085 @r0.40) · `guide_light` (0.80,0.815,0.83, metal 0.25) · `legend` (0.87,0.88,0.895, metal 0.15) · `logo_ink` (0.035,0.037,0.042) · `gasket` (0.022,0.023,0.026) · `seam` (0.16,0.168,0.18) · `metal_dark` (0.34,0.35,0.37, metal 0.85 @r0.30) · `port_black` (0.01,0.011,0.013) · `led` (0.86,0.95,1.0, emissive 0.62,0.84,1.0 ×2.4)。均无贴图。

---

## 4. 节点映射、pivot 与 Three.js 集成建议

### 4.1 轴、单位、包围盒（已从 GLB 实际二进制核对）

- **glTF 右手 Y-up、米**：`+Y` 向上（顶面）；`+Z` 朝向玩家（缺口、耳机孔一侧）；`−Z` 是远端顶边（USB-C、`Btn_LB/RB`、`Trigger_L/R`）；`+X` 手柄右侧（B、Stick_R、Capture）；`−X` 左侧（X、Btn_Dpad、Stick_L）。
- GLB 包围盒：X `−0.08227…+0.08227`，Y `−0.02979…+0.02887`，Z `−0.05824…+0.05738` m；中心 `(0, −0.00046, −0.00043)` m。若要求 Y=0 落地：`root.position.y += 0.0298`。
- 1 mm ↔ 0.001 m；模型宽 0.1645 m ≈ 16.45 cm。app 若按"任一维归一化"，按宽度 scale = desiredWidth / 0.16454。
- 根节点可直接 `gltf.scene`；无旋转包装。相机若正对顶面：放在 +Y 方向俯视；若像宣传图那样斜俯视，可从 `(0.15, 0.20, 0.28)` 看向原点。

### 4.2 逻辑节点 / pivot 表（sculta mm → glTF m）

> node 的 `translation` 即其 pivot；`pivot_gltf = (x, z, −y)/1000`。完整机器可读表在 [`output/glb_validation.json`](output/glb_validation.json) 的 `controls`。

| 逻辑输入 | GLB 节点 | 类型 | 子节点 | pivot（sculta mm） | pivot（glTF m） |
|---|---|---|---|---|---|
| 外壳 | `Body` | mesh | — | (0,0,0) | (0,0,0) |
| A | `Btn_A` | group | `Btn_A_Cap`, `Btn_A_Label` | (49.0, 13.2, 16.01) | (0.049, 0.0160, −0.0132) |
| B | `Btn_B` | group | `Btn_B_Cap`, `Btn_B_Label` | (60.0, 24.2, 19.45) | (0.060, 0.0194, −0.0242) |
| X | `Btn_X` | group | `Btn_X_Cap`, `Btn_X_Label` | (38.0, 24.2, 19.45) | (0.038, 0.0194, −0.0242) |
| Y | `Btn_Y` | group | `Btn_Y_Cap`, `Btn_Y_Label` | (49.0, 35.2, 22.89) | (0.049, 0.0229, −0.0352) |
| D-pad | `Btn_Dpad` | group | `Dpad_Up`, `Dpad_Down`, `Dpad_Left`, `Dpad_Right`, `Dpad_Center` | (−49.0, 24.8, 19.64) | (−0.049, 0.0196, −0.0248) |
| LB | `Btn_LB` | group | `Btn_LB_Body`, `Btn_LB_EndA`, `Btn_LB_EndB` | (−49.24, 46.05, 17.78) | (−0.0492, 0.0178, −0.0460) |
| RB | `Btn_RB` | group | `Btn_RB_Body`, `Btn_RB_EndA`, `Btn_RB_EndB` | (49.24, 46.05, 17.78) | (0.0492, 0.0178, −0.0460) |
| LT | `Trigger_L` | mesh | — | (−53.2, 43.5, 9.5) | (−0.0532, 0.0095, −0.0435) |
| RT | `Trigger_R` | mesh | — | (53.2, 43.5, 9.5) | (0.0532, 0.0095, −0.0435) |
| Options / Back | `Btn_Back` | group | `Btn_Back_Cap`, `Option_Dot_1..3` | (−20.6, 38.6, 23.96) | (−0.0206, 0.0240, −0.0386) |
| Menu / Start | `Btn_Start` | group | `Btn_Start_Cap`, `Menu_Bar_1..3` | (20.6, 38.6, 23.96) | (0.0206, 0.0240, −0.0386) |
| Guide / Stadia | `Btn_Guide` | group | `Btn_Guide_Cap`, `Btn_Guide_Logo` | (0, 1.2, 12.26) | (0, 0.0123, −0.0012) |
| Capture | `Btn_Capture` | group | `Btn_Capture_Cap`, `Capture_Bracket_1..4` | (12.6, 27.2, 20.39) | (0.0126, 0.0204, −0.0272) |
| Assistant | `Btn_Assistant` | group | `Btn_Assistant_Cap`, `Assistant_Dot_1..4` | (−12.6, 27.2, 20.39) | (−0.0126, 0.0204, −0.0272) |
| Left stick | `Stick_L` | group | `Stick_L_Cap`, `Stick_L_Trim` | (−29.4, 3.4, 12.95) | (−0.0294, 0.0129, −0.0034) |
| Right stick | `Stick_R` | group | `Stick_R_Cap`, `Stick_R_Trim` | (29.4, 3.4, 12.95) | (0.0294, 0.0129, −0.0034) |

静态装饰节点（直接子级）：`Body_Seam`、`Dpad_Gasket`、`Gasket_Btn_A/B/X/Y/Guide/Assistant/Capture/Back/Start`、`Gasket_Guide`、`StickRing_L/R`（橙色）、`StickBezel_L/R`、`StickWell_L/R`、`USBC_Trim/Port/Tongue`、`Headphone_Jack_Ring/Core`、`Mic_Hole`、`Status_LED`。

D-pad 子件局部信息：`Dpad_Up/Down/Left/Right` 各 356 tri，`Dpad_Center` 784 tri；它们的世界原点均 (0,0,0)（**相对于 `Btn_Dpad` 的局部位移是父 pivot 的相反数**）。`Stick_L_Cap` 1568 tri、`Stick_L_Trim` 1568 tri，情况相同。

**关键 pivot 规则（务必看）**

1. 所有按钮/摇杆/D-pad/肩键是**组节点**，其自身没有烘焙旋转（`rotation` 未写）→ 组的局部轴 = glTF 世界轴。绕组 pivot 旋转、沿世界轴平移都正确。
2. 组里的子网格 local translation 用来抵消父 pivot（几何体初始按世界坐标写入）。**不要把 `Dpad_*` 或 `Stick_*_Cap` 子节点单独旋转/平移** —— 它们会绕世界原点转。请操作 `Btn_Dpad` / `Stick_L` / `Stick_R` 组；子节点只适合做材质变色/高亮。
3. `Trigger_L/R` 是**单 mesh 节点**，节点原点就是铰链，几何相对铰链存储 → 直接转节点自身。
4. 对按钮做"按下"：`group.position.y -= 0.0006…0.0010`（恢复时加回）；这比旋转更安全、不会露缝。
5. `Body` 的顶点包围盒（sculta）X ±82.09、Y −57.20…51.53、Z −29.79…26.94；加全部装饰后总 bbox 如 §4.1。

### 4.3 输入 → 动画建议（Three.js 参考）

```js
const g = (n) => gltf.scene.getObjectByName(n);
const press = (n, d=0.0008) => { g(n).position.y -= d; };   // 例：按下；释放时 +=d

// 摇杆（组原点=面心）：X 轴前后、Z 轴左右；±20° 足够
function setStick(side, x, y) {            // x∈[-1,1] 右为正；y∈[-1,1] 玩家方向为正
  const s = g(`Stick_${side}`);
  s.rotation.x = 0.35 * y;                  // +X：帽顶向 +Z（玩家方向）
  s.rotation.z = -0.35 * x;                 // +Z：帽顶向 -X（左）；右推取负
}

// 扳机：节点原点=铰链；绕局部 X（左右轴）。负向为"扣下"（下端向 +Z/机身内收）
function setTrigger(side, v) { g(`Trigger_${side}`).rotation.x = -0.21 * v; }  // v∈[0,1] → 0…-12°

// D-pad：整体小倾斜，或按方向高亮 Dpad_* 子节点
function setDpad(x, y) {                     // y=+1 上（向 -Z 远端）；x=+1 右（+X）
  const d = g('Btn_Dpad');
  d.rotation.x = -0.07 * y;
  d.rotation.z = -0.07 * x;
  d.position.y = -0.0004 * Math.min(1, Math.hypot(x,y));
  // 还可用 g('Dpad_Up').material = highlightMaterial 等（材质可 clone）
}

// LB/RB：肩键按下——向下按 0.0008 m 或绕 X 转 ±0.10 rad；pivot 在肩部中点
// Back/Start/Guide/Capture/Assistant/A/B/X/Y：press(name) 即可
// LED：const ledM = /* material named 'led' */; ledM.emissiveIntensity = 1.2 + ...
```

- **映射逻辑**：键盘/手柄输入 → 逻辑名（A/B/X/Y、DPAD_*、LB/RB、LT/RT、L3/R3、BACK/START/GUIDE、CAPTURE/ASSISTANT）；用 `getObjectByName` 缓存节点；每帧把 0–1 值写入 rotation/position；释放时回 0。不需要 SkeletonUtils（无 skin）；`clone()` 也可用。
- 方向符号如与你的习惯相反，取反即可；本表来自新导出几何实测。D-pad 的 Up 是向图像上方/远离玩家（−Z）。
- 若要做"按钮发光/选中"：对 `Btn_A` 遍历 children 改 emissive 或替换材质；不要改 Mesh 的几何。

### 4.4 拾取、包围盒与层级注意

- `Raycaster.intersectObject(gltf.scene, true)` 命中 `Btn_A_Cap` → 用 `hit.object.parent.name` 得到逻辑名；D-pad 则拿到 `Dpad_Up` 等方向名（父 `Btn_Dpad`）。`Body` 与静态装饰不在控制表里。
- 组没有额外包围盒（Three 会按子节点算）；`Box3.setFromObject(gltf.scene)` 给总尺寸。
- 所有材质为 `MeshStandardMaterial`（GLB 无贴图/无法线图/无 AO 噪声）。建议：
  - `renderer.outputColorSpace = SRGBColorSpace; renderer.toneMapping = ACESFilmicToneMapping; toneMappingExposure ≈ 1.0–1.2`；
  - 用环境贴图（RoomEnvironment 或 studio HDR，强度 0.6–1.0）+ 一盏主光 + 柔和轮廓光；白色壳体在纯暗背景上需要环境光，否则会灰。
  - 无地面阴影：加 ContactShadows/ShadowMaterial 地面（主光开 shadow），或后期 SSAO；不要期待 GLB 自带阴影。
  - 材质可调：`shell_white` 若想更白可把 roughness 0.44→0.38、envMapIntensity 稍高；`stadia_orange` 是主视觉点，建议给环境反射；`led` 的 `emissiveIntensity` 可脉冲（原始 ×2.4 已烘焙）。`legend`/`guide_light` 有轻微金属感；无环境贴图会显得平。
  - 不需要关闭 `doubleSided`（sculta 默认 false，所有件都是闭合实体，背面剔除安全）。
- GLB 文件仅含一个 scene、无相机/灯光/动画；`GLTFLoader` 不报未知扩展（只有 `KHR_materials_emissive_strength`，Three r150+ 支持）。

---

## 5. 产出文件与验证证据

### 5.1 文件清单（`research\3d\`）

| 路径 | 内容 |
|---|---|
| **`output/stadia-controller.glb`** | 最终合并 GLB，1,410,112 B，SHA-256 `295b6dcf74dc7f34f4918cd755626fa40e1f10f9f8f21475ac3c85748f178e61` |
| `output/stadia_controller.sculta` | 最终源脚本副本（89,046 B；与根 `stadia_controller.sculta` 相同） |
| `output/renders/hero_iso.png` / `iso.png` | 1400×1400 等距主图（sculta 内置软件光栅化，无外置渲染器） |
| `output/renders/top.png` `front.png` `back.png` `right.png` | 1400×1400 单视图 |
| `output/renders/quad.png` | 1600×1600 四视图（F/R/T/ISO） |
| **`output/renders/hero_sheet.png`** | 2000×1300 汇总设计板（PIL 合成：iso + top/front/back/right + 指标） |
| `output/glb_validation.json` / `.txt` | GLB 二进制解析：节点、pivot、bbox、tri、材质、必需 ID 校验 |
| `output/model_observation.json` | `eval --strict --json` 的 70 部件不变量/体积/包围盒 |
| `output/lint.json` | `lint --json --scene` 的 findings（86 嵌合 + 1 薄缝）与 99 对接触 |
| `output/inspect_native.txt` | 原生 `sculta inspect` 结果（WT=ok NM=0 B=0 g=17；V=32996 F=65612） |
| `output/build_eval.txt` | `eval --strict --critique --scene` 实测日志（生成时产生） |
| `stadia_controller.sculta`、`scripts/`、`README.md`、`REPORT.md`、`SOURCES.md` | 规范源/生成器/文档 |
| `output/README.md`, `output/REPORT.md`, `output/SOURCES.md`, `output/scripts/` | 随产物打包的副本（`build.ps1` 自动复制） |
| `references/`、`references/derived/`、`references/_working/` | 参考图（18 张）、测量裁切、原始 JSON/HTML 留档（**不发布**） |
| `upstream/package`、`upstream/sculta-native`、tarball/zip | sculta 0.4.7 本地副本（GPL-3.0-or-later；不随应用发布） |
| `scratch/` | 中间试验（未采用方案、早期渲染）；可清理，非交付 |

应用侧副本：`src\StadiaHub.Web\public\models\stadia-controller.glb`（按 lead 要求复制；`build.ps1 -CopyToApp` 可重复此动作）。未改应用任何其它文件。

### 5.2 验证结果（实际输出）

- **严格评估**：`OK [~205–340 ms] parts=70 unit=mm`；全部 70 件 `WT=ok NM=0 B=0`；无 strict 错误。`--critique` 末尾出现 lint 警告（见下）。`boolean_approximate=false`（本次零布尔）。
- **原生 inspect**：`OK [291 ms]`；`stadia-controller: V=32996 F=65612 WT=ok NM=0 B=0 g=17 vol=401434.836 bbox=[-82.27,-57.38,-29.79]..[82.27,58.24,28.87] size=[164.54,115.62,58.66]`；各子部件均为 `WT=ok NM=0`；`g=17` 来自 8 个 pipe/环类件（每件 2 个通孔环 + 1 个 seam 环带等，闭合实体仍满足欧拉公式）。
- **GLB 自校验**（`scripts/validate_glb.py`）：
  - 84 nodes / 70 mesh nodes / 14 mesh-less group nodes / 70 primitives / 14 materials；
  - 39,498 glTF vertices / 65,612 triangles；
  - `missing_required: []`（23 个必需 ID 全部命中；含 14 个组 + D-pad 子件 + Stick_*_Cap）；
  - 包围盒/尺寸同 §4.1；所有要求的 `Dpad_*`、`Stick_*`、`Trigger_*` 存在；
  - 材质 14 个；仅 `led` 带 `KHR_materials_emissive_strength`，其它为标准 PBR。
- **lint**：`clean=false`，99 对接触检查；findings 共 87 条：`PART_INTERSECTION ×86`、`THIN_WALL ×1`（`Body_Seam: wall_proxy=0.0014 < 0.0050`）。
  - 86 条嵌合为有意设计：图标/字母嵌入按钮帽（`Assistant_Dot_*`、`Option_Dot_*`、`Capture_Bracket_*`、`Menu_Bar_*`、`Btn_*_Label`、`Btn_Guide_Logo`）、按钮帽/摇杆帽/肩键/扳机嵌入壳体（避免悬浮）、gasket 环半嵌、`Body`↔`Body_Seam`、`StickRing`/`Bezel`/`Well`/`Btn_LB_Body` 等相互搭接。sculta 的 lint 把任何体积交叠都报成 warning；因为本模型**未用布尔融合**（各部件需要独立做动画/替换材质），所以这些是预期的。
  - `Body_Seam` 是 0.6 mm 厚的装饰分模线：薄壁警告也预期；不影响水密（`WT=ok`）或视觉。
  - 这**不是**"lint clean"；如果验收硬性要求 lint 通过，需要把嵌合件布尔并合（会失去独立节点/变麻烦）或放宽 contact 检查；不建议仅为清 lint 做布尔。
- **渲染**：sculta 内置 4 个单视图 + quad + PIL 设计板；全部实际查看过（iso/top/front/back/right）。证据图见 `output/renders/`。
- **复现性**：`scripts/build.ps1` 一条命令重建（本机实测通过，本地 npm 路线约 8.1 s；见 §8）。

### 5.3 精确构建命令

```powershell
cd D:\Desktop\examples\手柄\stadia-hub\research\3d

# 全流程（GLB + 全部渲染 + validate + contact sheet + docs copy）
pwsh -File scripts\build.ps1
# 强制走 npx（WASM 冷启动；本机 19.4s）
pwsh -File scripts\build.ps1 -UseNpx
# 同时复制 GLB 到 src\StadiaHub.Web\public\models
pwsh -File scripts\build.ps1 -CopyToApp

# 最小手工命令（GLB + iso）
npx -y sculta-3d eval --strict --scene --out output\stadia-controller.glb --render output\renders\hero_iso.png --view iso --size 1400 stadia_controller.sculta

# 本地 tarball 路线
node upstream\package\bin\sculta.mjs eval --strict --scene --out output\stadia-controller.glb --render output\renders\hero_iso.png --view iso --size 1400 stadia_controller.sculta

# 验证
python scripts\validate_glb.py output\stadia-controller.glb output\glb_validation.json
upstream\sculta-native\sculta.exe inspect --unit mm output\stadia-controller.glb
```

---

## 6. 精度差距与已知限制（诚实清单）

1. **不是扫描/照片摄影测量重建**：比例来自 2D 参考读数（俯视照片 11.1 px/mm 标定 + 多角度目测）；误差大致 1–2 mm 量级，按键布局按 163 mm 宽度读值后略作取整（ABXY 直径 +0.5 mm、Guide +1.5 mm、小按钮 +1.5 mm 以利图标可读）。
2. **整体尺寸**：164.5 × 115.6 × 58.7 mm vs 官方 163 × 105 × 65 mm。深度多 ~10 mm 主要因为壳体本身 108.7 mm + 扳机后凸至 60.4 mm + 分模线外凸；高度少 ~6 mm（壳体垂降 56.7 mm；扳机没有垂到握把底以下）。如果用官方尺寸做贴合碰撞体，请以 §4.1 的实测 BBox 为准。
3. **顶面是倾斜平面**（17.36°），没有做真实的中部微拱/双曲面；握把的掌托曲线也只由 2D 轮廓 + 均匀 FFD 产生，没有独立的掌心凸包。
4. **D-pad** 被拆成 4 个象限 + 中心碗来满足 `Dpad_Up/Down/Left/Right` 独立节点；真实 Stadia D-pad 是一体式十字（照片上看不到中心 X 形分缝）。这是为了运行时映射做的有意取舍（分缝很细，视觉上仍读作 D-pad；见 hero_sheet / top）。若要绝对还原，可改回单 mesh（在 `make_sculta.py` 里删掉 quadrant 切分，用 `cross` 整体放样即可）。
5. **扳机**：目前是 12.5 mm 厚枕形盾片 + 20° 后倾，没有做出参考里可见的正面指槽/凹面、根部连接件与转角过渡；背面看是较圆的拨片（见 back.png），侧面轮廓/长度/位置合理但非精确造型。`Trigger_L/R` 当前绕铰链 ±12° 是视觉近似，可能轻微穿入背面壳体。
6. **肩键**：简化成沿肩线的一小段圆角扫掠 + 球端，只覆盖顶边靠外的弧段（x≈−61…−36）；真实 L1/R1 可能更贴合转角/有更明显的按键缝隙与内侧斜面。顶视看肩键像黑色"小耳朵"是当前最明显的造型妥协（位置/大小参照 9to5 俯视，但不及真实件贴合）。
7. **没有真实开孔**：按键/摇杆/端口都是叠在壳体上的"帽 + 暗缝环/井盘"，没有用布尔切出凹腔；因此近看没有参考中的真实下陷深度/侧壁间隙。USB-C、耳机孔是贴壁的金属环/管 + 黑色内部，不是空心孔。
8. **缺少的细节**：底壳电池盖/铭牌/序列号、螺丝、防滑纹理、摇杆帽边缘的细齿纹、扳机/肩键上的 L1/L2 小字、背面壳体接缝、麦克风/状态灯的真实位置与小孔阵列、更深的分模线与倒角变化。`Status_LED` 位置只做了近似（Guide 右侧 9.3, 2.4）。
9. **图标/Logo**：全部从 2500 px 照片阈值描摹（Stadia S 60 点、Capture 4 括号、Assistant 4 点、Options 3 点、Menu 3 条），不是官方矢量/字体；ABXY 用的是 `text3d` 内置矢量字体，字形与 Stadia 官方字不完全一致（字母外轮廓略窄）。Stadia S 形状在 14 mm 按钮上可辨识。
10. **材质/光照**：只有 14 个纯色 PBR 因子（无贴图/法线/AO/粗糙度贴图），塑料颗粒感/橙色橡胶的微纹理没有；sculta 内置渲染是软件光栅（无阴影/无真反射），所以自带渲染偏"灰白"、黑件接近纯黑；在 Three.js 里加环境贴图/接触阴影会明显更好看。白色在自带渲染中约 `#c9c9c9`，是光照所致，不是材质值错（已把 sRGB 提到 0.95）。
11. **没有 LOD/精简**：65,612 tri（最大件 Body 16,848；肩键球体 3×960×2=5,760；文字/图标合计 ~4,500）；对桌面 app 足够，移动端可 `decimate` 或导出时加 LOD。GLB 1.41 MB 未做 Draco 压缩。
12. 没有 UV/切线、没有动画、没有相机/灯光；如果有贴图/动画需求需后续工具或 Three.js 端补。
13. 校验上的 caveat：`lint` 非 clean（见 §5.2）；`eval --critique` 也会输出这些警告。不要误报"完全 lint clean"。

---

## 7. 许可与发布建议

- **sculta 0.4.7**：npm 包与仓库为 **GPL-3.0-or-later**（tarball 内含 `LICENSE`）。我们只在**构建期**运行它（WASM 或原生 exe），没有把 sculta 代码/二进制打包进 GLB 或 app。一般理解：工具的输出（几何数据）不因工具许可证而自动变为 GPL；`.sculta` 源脚本是否被视为 GPL 衍生作品存在法律不确定性。**保守做法**：把 `.sculta`、构建脚本按 GPL-3.0-or-later 兼容方式随仓库提供并保留 sculta 的版权/许可声明；不要随闭源安装包分发 `upstream/` 中的 sculta 二进制/WASM（如要分发，需同时提供其源码与 GPL 文本）。这不是法律意见。
- **本模型**：几何体为原创程序化构造；GLB 内**没有**任何第三方模型/图片/贴图。`references/` 内的编辑类图片（9to5、The Verge、Android Authority、Tom's Guide、TurboSquid、iFixit、marc.tv、Sketchfab Editorial 等）和 Sketchfab 扫描仅本地参考，**不得**随 app 或公开 repo 镜像分发；CC BY-SA 2.0 的 Simon Waldherr 五张如再分发需署名 + 同许可；CC0 两张可自由使用（保留署名更规范）；iFixit 图仅非商业。`references/_working` 里抓取的整页 HTML 也不要发布。
- **品牌/外观**：Google、Stadia、Stadia S 标志与手柄外观属 Google 的商标/设计资产；本模型是研究/粉丝向重建、非 Google 授权。若 Stadia Hub 对外发布，建议注明 "not affiliated with Google"，并考虑将 S 图标和 ABXY 字体换成自创替代（图标形状不是官方矢量，但可能仍被视为近似商标）。CC0 爆炸图与 CC BY-SA 实拍也不要在宣传中暗示 Google 认可。
- **应用侧**：`src\StadiaHub.Web\public\models\stadia-controller.glb` 为本次交付副本；应用仓库应保留一份 `THIRD_PARTY_NOTICES`（sculta GPL-3.0-or-later 署名 + 参考图许可摘要，链接 SOURCES.md）。若只发 GLB 和自写展示代码，不强制附带 sculta，但建议在 README 致谢 sculta 并保留许可副本。

---

## 8. 复现与环境

- 环境：Windows；Node **v24.15.0**、npm 11.12.1；Python **3.13.13**（Pillow 12.2.0、numpy、opencv 5.0.0、shapely 已装，仅生成器/contact sheet 用）；无 Rust 工具链。Playwright/浏览器未参与建模。
- 目录：`research/3d/{stadia_controller.sculta, scripts/, output/, references/, upstream/, scratch/}`。
- 干净重建：`pwsh -File scripts/build.ps1` → 生成 `output/stadia-controller.glb`、7 张渲染、验证 JSON、inspect、lint、文档副本；离线路线优先用 `upstream\package`，缺失时 `-UseNpx` 走 npx（需网络）。
- 复算生成器（可选）：`python scripts\extract_icons.py` → `python scripts\gen_assets.py` → `python scripts\make_sculta.py`。`gen_assets.py` 依赖 `references\derived\_zoom_*.png` 与 `scratch\icons_raw.json`（已存在）。数值数据（`scratch/assets.json`）与 `.sculta` 一致。`scripts\gen_outline.py`/`gen_slices.py` 是最初轮廓/切片推导留档。
- 渲染：全部是 `sculta render --scene --view <iso|top|front|back|right|quad> --size <px> --out ...`；没有后处理修改模型，`hero_sheet.png` 只是 PIL 排版合成。

---

## 9. 证据索引

- 参考许可/来源速查：[`SOURCES.md`](SOURCES.md)；实际参考图：[`references/`](references/)（18 张）；测量裁切：[`references/derived/`](references/derived/)。
- 机器可读节点/pivot/bbox：[`output/glb_validation.json`](output/glb_validation.json)；纯文本摘要 [`output/glb_validation.txt`](output/glb_validation.txt)。
- 原生 inspect：[`output/inspect_native.txt`](output/inspect_native.txt)；lint findings：[`output/lint.json`](output/lint.json)。
- 构建日志：[`output/build_eval.txt`](output/build_eval.txt)；`eval --json`：[`output/model_observation.json`](output/model_observation.json)。
- 渲染目录：[`output/renders/`](output/renders/) — 推荐先看 [`hero_sheet.png`](output/renders/hero_sheet.png)、[`hero_iso.png`](output/renders/hero_iso.png)、[`top.png`](output/renders/top.png)、[`back.png`](output/renders/back.png)、[`right.png`](output/renders/right.png)。
- 源：[`stadia_controller.sculta`](stadia_controller.sculta)；脚本：[`scripts/build.ps1`](scripts/build.ps1)、[`scripts/validate_glb.py`](scripts/validate_glb.py)、[`scripts/gen_assets.py`](scripts/gen_assets.py)、[`scripts/make_sculta.py`](scripts/make_sculta.py)、[`scripts/extract_icons.py`](scripts/extract_icons.py)。
- 上游 sculta 文档副本：[`upstream/package/SKILL.md`](upstream/package/SKILL.md)、[`upstream/package/docs/reference/cli.md`](upstream/package/docs/reference/cli.md)、[`upstream/package/docs/reference/language-and-formats.md`](upstream/package/docs/reference/language-and-formats.md)。

