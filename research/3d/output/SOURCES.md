# Stadia Controller 参考图片：来源、许可与使用边界

研究目录：`research\3d\references\`。所有图片**仅作为本地建模/测量参考**；最终 GLB 不含任何贴图或外部网格，参考图片目录不随应用发布。

## 1. 用户指定的 3dmodels.org 页面

- 目标页：<https://3dmodels.org/zh/3d-models/google-stadia-controller/>
- 结果：**无法以无头 HTTP 获取**。`Invoke-WebRequest` 超时；改用浏览器 UA + `Accept`/`Accept-Language` 的 curl 得到 **HTTP 403**，正文是 `Security check - 3DModels` 的浏览器验证页（已存 `_working/_page_3dmodels.html`，353,281 bytes），不是模型页内容。`web_fetch` 也失败。未尝试绕过验证。
- 通过搜索索引可确认该页信息：商品编号 `h3dA214487`，价格 **$40**（Pro 价约 $24），360 预览 <https://3dmodels.org/zh/360-view/?id=214487>；描述为"基于真实 Google 游戏机原始尺寸，所有主要部件为独立对象"。它是**付费商业模型**，只能看预览，不能作为可复用资产。
- 结论：用户想要的"参考图"改由开放许可的等价来源获得（见下）；3dmodels.org 只作为"目标产品/外观描述"的旁证，未下载或使用其模型文件。

## 2. 最终采用的参考图（`references\`）

| 文件 | 来源 / 作者 | 许可 | 用途与边界 |
|---|---|---|---|
| `cc0_exploded_zerforschung_1280.png` | Wikimedia Commons：[Exploded-view-drawing Google Stadia Controller (transparent bg)](https://commons.wikimedia.org/wiki/File:Exploded-view-drawing_Google_Stadia_Controller_(transparent_bg).png)；作者 **zerforschung.org**；原项目 <https://zerforschung.org/posts/stadia-controller-explosionsgrafik/> | **CC0 1.0**（公有领域贡献） | 主要布局/尺寸依据：顶壳轮廓、D-pad/ABXY/摇杆/小按键位置、摇杆井与肩键相对关系；可自由再分发（已署名） |
| `cc0_exploded_zerforschung_preview.jpg` | 同上，原项目的 1512×1801 预览 JPEG | **CC0 1.0** | 同上（小尺寸预览） |
| `cc0_front_ubahnverleih_1280.jpg` | Wikimedia Commons：[Google Stadia Controller.jpg](https://commons.wikimedia.org/wiki/File:Google_Stadia_Controller.jpg)；作者 **ubahnverleih** | **CC0 1.0** | Clearly White 3/4 实物照片：按键布局、摇杆帽、橙圈、材质观感 |
| `cc-by-sa-2.0_simonwaldherr_52656461662.jpg` | Commons：[Stadia Controller (52656461662).jpg](https://commons.wikimedia.org/wiki/File:Stadia_Controller_(52656461662).jpg)；作者 **Simon Waldherr** | **CC BY-SA 2.0**（<https://creativecommons.org/licenses/by-sa/2.0>） | 正面顶视：小按键图标、Stadia 按钮、摇杆帽 |
| `cc-by-sa-2.0_simonwaldherr_52656461717.jpg` | Commons：[Stadia Controller (52656461717).jpg](https://commons.wikimedia.org/wiki/File:Stadia_Controller_(52656461717).jpg)；作者 **Simon Waldherr** | **CC BY-SA 2.0** | 深色机身 3/4：橙圈/摇杆/机身过渡，另可见手柄背面一角 |
| `cc-by-sa-2.0_simonwaldherr_52656461747.jpg` | Commons：[Stadia Controller (52656461747).jpg](https://commons.wikimedia.org/wiki/File:Stadia_Controller_(52656461747).jpg)；作者 **Simon Waldherr** | **CC BY-SA 2.0** | Clearly White 3/4：整体轮廓、握把、摇杆高度 |
| `cc-by-sa-2.0_simonwaldherr_52656461792.jpg` | Commons：[Stadia Controller (52656461792).jpg](https://commons.wikimedia.org/wiki/File:Stadia_Controller_(52656461792).jpg)；作者 **Simon Waldherr** | **CC BY-SA 2.0** | 俯斜视：肩部黑色件、USB-C 朝向、顶面弧度 |
| `cc-by-sa-2.0_simonwaldherr_52657439048.jpg` | Commons：[Stadia Controller (52657439048).jpg](https://commons.wikimedia.org/wiki/File:Stadia_Controller_(52657439048).jpg)；作者 **Simon Waldherr** | **CC BY-SA 2.0** | 近正面俯视：两侧握把与中桥比例、白色材质 |
| `free-standard_sketchfab_kaoruboy_scan_thumb.jpg` | Sketchfab：[Google Stadia Controller 3D Scan](https://sketchfab.com/3d-models/google-stadia-controller-3d-scan-2d864b5c875647c29ca2cd9a044d8a14)；作者 **KaoruBoy** | **Sketchfab Free Standard**（需署名；可商用/衍生但受平台基本限制） | 深灰扫描缩略图，验证机身握把体量与轮廓；**只作参考**。模型可下载（38,365 faces，Free Standard），但 `/v3/models/{uid}/download` 返回 **401**（需登录），未取得扫描网格，更未导入 GLB |
| `editorial_sketchfab_paulchambers_founders.jpg` | Sketchfab：Google Stadia Controller – "Founders Edition"（及 Clearly White / Just Black / Wasabi 同系列）；作者 **Paul Chambers** | **Editorial**（仅编辑/参考用途） | Founder 深蓝配色、Stadia S 标志、握把高光与材质参考；4 个变体缩略图见 `_working\sketchfab_Google_Stadia_Controller_*.jpg`。不随成品发布 |
| `editorial_9to5google_topdown.jpg` | 9to5Google 图库（2019-03）：<https://9to5google.com/wp-content/uploads/sites/4/2019/03/google_stadia_controller_9.jpg>；图集文章 <https://9to5google.com/2019/03/19/google-stadia-controller/> | 版权归 9to5Google（编辑使用） | **布局测量的主依据**（2500×1250 正俯视）：按 163 mm 宽标定后读出按键中心/直径；本地测量网格与图标裁切见 `derived\`。不随成品发布 |
| `editorial_9to5google_button_diagram.jpg` | 9to5Google / Google 官方按键示意图：<https://9to5google.com/wp-content/uploads/sites/4/2019/11/stadia-controller-buttons-2.png>；文章 <https://9to5google.com/2019/11/14/google-explains-stadia-controller/> | 版权归 9to5Google / Google（编辑使用） | 确认 Stadia / Status Light / D-pad / L3 / R3 / ABXY 的官方命名；不随成品发布 |
| `editorial_androidauthority_back_side.jpg` | Android Authority（2019-11）Founders Edition 背面侧拍：<https://www.androidauthority.com/wp-content/uploads/2019/11/Google-Stadia-Founders-Edition-controller-back-side-on-rail-1536w-864h.jpg> | 版权归 Android Authority（编辑使用） | 肩键/扳机/ USB-C 的背部相对位置与高度；不随成品发布 |
| `editorial_tomsguide_side_trigger.jpg` | Tom's Guide（Future plc）CDN 图片：<https://cdn.mos.cms.futurecdn.net/6rHHLQe8JkeyVkfjmkiwzN.jpg>（经 Bing 图片搜索定位） | 版权归 Future plc（编辑使用） | 侧面看 L1/L2：扳机长度、与握把/机身缝隙、分模线走向；不随成品发布 |
| `editorial_turbosquid_back_render.jpg` | TurboSquid 商品模型预览（back）：<https://p.turbosquid.com/ts-thumb/s6/PUcON2/67/back/png/1624918776/1920x1080/fit_q87/6292ccd7c213353de58b73cff21cb0fdd7931222/back.jpg> | 版权归原作者/TurboSquid（仅参考） | 背部视角：扳机与肩键的比例、背部外观；不随成品发布 |
| `editorial_marc_usbc.jpg` | marc.tv：<https://marc.tv/media/2022/09/stadia-controller-usbc.jpg> | 版权归 marc.tv（编辑使用） | USB-C 位于顶边中央的实拍参考；不随成品发布 |
| `editorial_theverge_topdown_black.jpg` | The Verge（Vox Media，2019-11）：<https://cdn.vox-cdn.com/thumbor/wXGiXgsgUHvHtkQxKrJpcUtDwpw=/0x0:2040x1360/1920x0/filters:focal(0x0:2040x1360):no_upscale()/cdn.vox-cdn.com/uploads/chorus_asset/file/19376603/akrales_191113_3779_0309.jpg> | 版权归 Vox Media（编辑使用） | Just Black 正俯视：肩键在顶边的露出方式、摇杆井同心圈细节；不随成品发布 |
| `editorial_ifixit_rear.jpg` | iFixit 指南 [Google Stadia Controller Triggers Replacement](https://www.ifixit.com/Guide/Google+Stadia+Controller+Triggers+Replacement/143466) 图：<https://guide-images.cdn.ifixit.com/igi/iTCXlvI5L5OpWLV4.medium> | iFixit 内容 **CC BY-NC-SA 3.0**（非商用/相同方式共享） | 无扳机的背面轮廓（握把鼓包、背壳分缝）；不随成品发布 |

### 派生/工作文件

- `derived\_measure_grid.jpg`、`derived\_zoom_*.png`、`derived\_crop_*.png`：从 `editorial_9to5google_topdown.jpg` 裁切放大，用于读取坐标及描摹 Stadia S / Assistant / Capture / Options / Menu 图标（阈值轮廓 + `cv2.approxPolyDP` 简化，坐标再缩放到本模型按钮直径）。这些衍生图继承源图的编辑版权，仅留作可追溯证据，不发布。
- `derived\` 里没有贴图：GLB 中没有任何图像或纹理，图标全部是几何体。
- `_working\`：原始抓取页面/JSON（Sketchfab API、Commons API、Bing/3dmodels HTML）、失败/未采用的候选图、Stadia logo SVG 尝试等。**不要发布**；包含第三方版权内容与完整页面。

### 尝试但未采用

- `<https://commons.wikimedia.org/wiki/File:Stadia_logo.svg>`（Google LLC，Public domain）：想直接取官方 S 矢量路径；`upload.wikimedia.org` 对该文件反复 **429**，未取到；最终 S 图标由参考照片阈值描摹后几何化，并非官方 SVG。
- 3D 扫描网格（KaoruBoy，Sketchfab）：下载端点 401，未取得；没有导入任何外部模型。
- 3dmodels.org 360 预览：无头访问 403，未取得。

## 3. 使用与再分发建议

1. **本目录（`research\3d\references\`）仅作研究留档，不进入安装包/静态站点。** 其中多数编辑类图片有版权；Simon Waldherr 的 5 张为 CC BY-SA 2.0（再分发需署名+同许可）；iFixit 图仅非商用；3dmodels/Sketchfab 扫描均未下载/未嵌入。
2. 最终 GLB 与 `.sculta` 都是重新构造的几何体，不包含上述图片的像素，也不包含 Sketchfab/TurboSquid 网格。视觉造型是"参考多张图后的人工/程序化重建"。
3. Stadia 名称、S 标志与手柄工业设计属于 Google 的商标/设计资产；本项目是粉丝向、研究性重建，非 Google 授权。若应用要公开商用发布，建议评估商标/外观风险，必要时把 S 图标与 ABXY 字形换成中性替代。
4. CC0 的 zerforschung 爆炸图与 ubahnverleih 照片可用于宣传/演示（保留署名更稳妥）；使用时请保留本文件的署名与许可记录。
