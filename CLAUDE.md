# 项目接续入口（每次会话先读）

## 2026-12-19 接手状态

- 当前开发副本在 D:\Codex\lingmu-survival，分支 codex/chapter1。Unity 6000.3.28f1，第一章优先，战斗为「乘风 · 罐罐弹」。下方旧记录中的回合制、进度、分工和目录只供回溯。
- 第十五批 4de8d322 是原试玩版基线。第十六批已恢复在此副本。新旧修桥提示、图鉴研究、码头风向、扩建、家具套组、碎片和果酥、结算以及主角走跑已更新。详见 docs/31_第一章打磨计划.md 和 docs/05_开发日志.md 最新记录。尚未推送或覆盖原试玩目录。
- 本次产生的文件统一放在 D:\Codex 下。原桌面开发目录和 D:\lingmu-play 保持原样。旧脚本会切回桌面或向其他位置写文件，运行前先确认输出位置。
- 本次 Unity 运行获准使用必需的系统缓存和授权日志。主测试日志和结果在 D:\Codex\work\lingmu-20261219\ch1。隔离的 Library 缓存已将性能测试包额外的 TestResults.xml 指到同处。重建缓存后要重新核对该路径。
- 游戏界面实拍见 art/raw/ref_qxn/report_n3.md，动作对比见 art/raw/qxh_check/report_r4.md。这些是本地验收材料，不随 Git 同步。

## 2026-12-23 精修分支

- 分支 `claude/chapter1-motion`。先读 `docs/35`：道具工具链、动作、特效、小屋、数值和预算。场景道具用 `tools/kit` 生成，不要再给单件道具配贴图。
- Unity 正在运行时不要改 `unity/Assets`，道具脚本要设 `KIT_OUT`。D 盘剩余不足 3.5 GB 时不要跑长测试。

## 项目一句话
横屏 2.5D 手游《暖云》（英文 Warm Cloud【建议】，2026-11-21 负责人定名），**饥荒 + 浮岛 + 星露谷 + 宝可梦**：在云海上的家园浮岛种田、照顾宠物、和居民来往；带着宠物乘飞艇去随机生成的远征浮岛采集、制作、熬过有雾怪的夜晚（中度生存）；遇到野生宠物进行回合制对战，打弱后用捕宠网捕捉。画面和 UI 以负责人自己的 7 张风格示例为准。

**产品形态**：国内手游（安卓 + 苹果），免费下载，收入来自外观 + 季节通行证 + 月卡，**不卖数值**。宠物有完整养成线。美术用 AI 出图（GPT Image 2.6，负责人出图，AI 写提示词和做后期）。

## 负责人与协作方式
- 项目负责人：游戏运营出身，非技术背景。决定核心体验、范围、取舍和验收结论。
- AI（Claude）：在授权范围内做策划拆解、写代码、整理素材、做验证。
- 和负责人沟通用**中文**，少用术语；需要决策时给推荐项和理由。
- 负责人授权（2026-11-08）：玩法细节和数值由 AI 判断，写进文档标【建议】并在汇报里说明；只有方向性问题（美术风格、商业化、范围取舍、花钱的事）才停下来问。
- **三方分工（负责人 2026-11-27 定）**：Claude 总负责（代码、数值、玩法、全量测试和严格审核，助手的产出都要过 Claude 才进仓库）；**Antigravity**（Gemini，负责人选的 Neon 高思考，模型 id `M535`）负责文风、内容填充、提示词和生图提示词——`python tools/ai/agy.py ask <brief.txt> --out reply.md`（要先开着 Antigravity 桌面程序；它能读项目文件，但我们让它把结果写到 `D:\ClaudeTools\agy\`，不直接改仓库）；**GPT**（Codex 命令行，`gpt-6.2-astra`，走负责人的 ChatGPT 订阅出图）负责出图、贴图、模型贴图细化和多视图——`python tools/ai/codex.py <brief.txt> --cwd <输出目录> [--img 参考图]`（Codex 程序复制在 `D:\ClaudeTools\codex\`，要明确让它用内置 image_gen 画，否则它会用代码画）。3D 模型仍走 Tripo 网页（Chrome）。

## 历史状态（2026-11-26）
- **主线已转 Unity（负责人 2026-11-14 决定）**：工程在 `unity/`（Unity 6000.3.28f1 + URP，编辑器在 `D:\Program Files\Unity 6000.3.28f1\Editor\Unity.exe`）。规则在 `Assets/Scripts/Rules`（从网页版逐项移植，`RulesParityTests` 对照）；5 个场景（标题、家园岛、远征岛、小镇、小屋）全部由代码生成：`-executeMethod LingmuScenes.BuildAll`。测试：EditMode 45 项、PlayMode 6 个流程（截图在 `D:\ClaudeTools\unity\ui_*.png`）。11-26（晚）完成全栈“去 AI 鼓包感”界面重构与四图一室精修：`UiKit` 改为 4×4 超采样哑光纸感程序面板与燕麦色无描边方格，双行磨砂深橄榄 HUD 状态卡、归一化视口 UV 锚定的世界交互标牌与零偏移云海拍立得大地图、`5×4` 背包排布、高清居民半身立绘与横向错位景深对话；地面重绘多层阳光草甸、不规则折面踏脚石、杉木农田包边与放射砖广场，云脊填平地平线断层，实装 Tripo 4K 智能网格 `C20_bed` / `C29_fence` / `C30_bridge`（含岩石云雾桥台）与 3D 迷雾精灵 `C43_fog_spirit` 及无遮挡剖切精装小屋；新增真合页开箱光效（`ChestProp`）、工具挥砍弧光轨迹（`ToolTrail`）、全场景领队宠物跟随与家园漫步打工互动（`CompanionPets.cs`）及野生宠物昼夜生态（`20_玩法内容计划.md` 第 2 批已落地）。外置浏览器操作固定走本机 Edge CDP `9222`（`D:\ClaudeTools\edge_external`），AI 审稿与协同脚本 `tools/ai/gpt.py` 默认走 `gpt-6.2-astra` 流式最高思考（`effort=max`）。下一步：按 `docs/20_玩法内容计划.md` 推进第 3–6 批玩法内容（分次交材料与小镇告示板 → 图鉴调查与研究员星级 → 雾林灯塔主线）。批处理命令和踩过的坑见 `docs/05_开发日志.md`。
- **界面约定（2026-11-21）**：字号表和点击区在 `UiKit`（`FsTitle 40 / FsBody 32 / FsSub 28 / FsMin 26`、`TouchMin 88`），Label 低于 26 自动抬到 26；本机设置（字号、画质、帧率、音量）在 `UI/Prefs.cs`，不进存档。伙伴面板（照顾 / 技能 / 养成）和图鉴在 `UI/GameUI.Pets.cs`。界面美术走"暖云手绘"：平涂哑光、暖可可手绘线、奶油底、低饱和粉彩，大框稳内容轻；负责人否掉了厚重的木框、黄铜、高光（`docs/18` 视觉主题）。零件图在 `Resources/UI/Kit`（`UiKit.Kit / KitImage / IconButton / CloseButton / ActionIcon / ElementBadge`），标题页美术在 `Resources/UI/Title`；`Panel` 的描边烘在运行时贴图里（`CreamDark` 和半透明自动平涂），`Button` 自动选可读的字色；动效用 `UiMotion`（Bob / Drift / Pulse / PopIn）和 `UiPress`，同一个物体不要既 Pulse 又 UiPress（用 `TitleUI.Wrap` 包一层）。物品类界面共用 `GameUI.Items.cs`（`ItemTabsRow / SlotGrid / Slot / ProductCard / DetailCard / Stepper / MainButton / HowTo`），格子重填时保留滚动位置（`Fill` 末尾 `ApplyScrolls`），面板只在第一次打开时弹出（`poppedFor`）；选中的页签用 `UiKit.Picked`，实心 `Yellow` 只给动作按钮；`Panel` 里的圆形贴图按整张画（九宫格会变圆角方块）。卡片类面板在 `GameUI.Cards.cs`（`Ask` 确认框、`Celebrate` 庆祝卡），居民在 `GameUI.Talk.cs`，地图 / 布置在 `GameUI.Map.cs`。流程测试截图把界面按游戏里的真实方式叠在场景上（`Shot`），别再把画布切到 3D 相机里截。改规则时网页版 `game/src/systems/` 一起改，再跑 `node tools/logic-test.mjs`、`node tools/unity/export_data.mjs`、`node tools/unity/export_parity.mjs`。
- **声音全部由程序合成**（2026-11-21，负责人同意先由 AI 生成）：`python tools/audio/make_audio.py [sfx|music|ambience]` → `unity/Assets/Resources/Audio/`；`UI/GameAudio.cs` 按地图、昼夜、对战自动切换音乐和环境音，一次性音效用 `GameAudio.Play("名字")`。不要放进来路不明的音频。
- **宠物骨骼和动作由 AI 在 Blender 里做**（2026-11-16，负责人在 Tripo 网页绑的骨架放进 Unity 是倒的）：`tools/blender/rig_pet.py` + 每只宠物的关节文件 `tools/rig/<宠物>.json`（检查工具 `overlay.py`、`slices.py`、`sheet.py`）；Unity 里用菜单 Lingmu/Render Pet Previews 检查。关节在模型朝 +X 时标注，导出前转到朝 Blender +Y（实测这样在 Unity 里朝前）。6 只宠物、主角和 3 个居民都由它绑定，各有 idle / walk / run / happy。
- **贴图精修用 GPT 当助手**（负责人 2026-11-20 同意，密钥只在 Windows 用户环境变量 `OPENAI_API_KEY`，不进仓库）：`tools/ai/gpt.py`（看图评审 / 修图 / 出图，可透明背景）；模型贴图精修流水线 `tools/ai/enhance_model.py` + 任务表 `tools/ai/enhance_jobs.json`（渲染 9 个角度 → GPT 重画细节 → 对齐 → `tools/blender/texture_views.py` 投回 UV → `compose.py` 合成），`install_textures.py` 装进 Unity 并写进关节文件的 `texture`；草丛、花、云、雾的贴图由 GPT 画成 2×2 图集（提示词在 `tools/ai/prompts/`，原图在本机 `art/raw/ai_env/`，`tools/art/sprite_sheet.py` 裁切）。
- **负责人看游戏**：用 Unity Hub 打开 `D:\lingmu-play\unity`（git worktree，分支 `play`，说明见 `docs/17_用Unity看游戏.md`）。AI 在桌面的工程里开发和跑批处理；提交后用 `git -C D:/lingmu-play reset --hard claude/sweet-mccarthy-tbgtnu` 更新副本（负责人的 Unity 会自动改写 .meta、字体图集等，这些改动直接丢掉；副本里不放任何手工改动）。
- 网页版 `game/` 保留作规则参照；下面网页版的条目是转 Unity 之前的记录。
- 阶段：M1。**M1 开发任务全部实现（T02–T08、T10、T19、T20、T25），M2 开发任务全部实现（T21–T24），待负责人验收**：Phaser 4.2.1 横屏占位岛、摇杆/键盘移动、宠物跟随与切换、焰尾狐化形演示；界面框架（HUD、面板栈、演示面板）；宠物/技能/性格数据和属性、伤害、经验、捕捉、进化公式（`systems/petMath.js`）；存档（`systems/save.js` + `GameSession.js`：校验码、备份回退、版本迁移、自动存档）；时间昼夜与每日结算（`systems/time.js`，占位帐篷睡觉）；生命与饱食、吃东西（`systems/survival.js`、`inventory.js`）。远征岛随机生成（`systems/islandGen.js`）；飞艇出发与返回、倒下临时处理（`systems/travel.js`）；采集与制作（`systems/crafting.js`、`data/recipes.js`）；回合制宠物对战与捕捉（`systems/battle.js`、`scenes/BattleScene.js`）、队伍面板（`systems/party.js`）；倒下与失物包（`systems/travel.js`）；夜晚雾怪与光照（`systems/night.js`）；扎营、营火燃料、帐篷、开宝箱（`systems/camp.js`）；宠物探索技能、地图、家园仓库（`systems/explore.js`）；新手引导（`systems/guide.js`，T42）；M3：新手保护（前 3 天倒下不掉）、种田与出货（`systems/farm.js`、`data/crops.js`、`scenes/play/farm.js`，T11）；宠物照顾、打工、羁绊（`systems/petcare.js`，T12）；每日小任务（`systems/daily.js`，T44）；养成：进化、升星结晶异色图鉴、技能书、化形（`systems/growth.js`，T27/T28/T29/T39）。**M3 开发任务全部实现**。M4：风铃小镇（`systems/town.js`、`data/npcs.js`、`data/quests.js`、`scenes/play/town.js`，T13）；买地扩建与修桥（`systems/progress.js`，T14）；家园小屋与布置家具（`systems/house.js`、`scenes/play/house.js`，T15）；标题页与开局三选一（`scenes/TitleScene.js`，开局宠物 4 级，T16）。**M4 开发任务全部实现**。界面自动检查 166/166、逻辑检查 467/467、长测通过。存档版本 5。
- 界面零件：main 分支上的 HUD V4 整包 + V5 手绘候选已逐张检查（`docs/13_出图包/出图清单.md` 附录一：可直接用 / 修一下能用 / 先留着 / 不能用），可用的由 T54 接入；main 上的界面零件队列有 48 张图只在 ChatGPT 临时文件夹、没上传。
- **转 3D（负责人 2026-11-11 决定，路线 B）**：`docs/14_3D试验.md`。Three.js（`game/vendor/three/`，importmap 在 `index.html`），`?3d=1` 打开（`&q=low` 低画质），默认仍是 2D。`game/src/view3d/World3D.js` 只负责画世界（读 PlayScene 的数据），规则 / 存档 / Phaser 界面不动。**地图素材库** `game/src/view3d/kit/`（terrain 岛屿、悬崖、台阶地形、山、小路；water 池塘；grass 草叶；flora 树石灌木雾晶巨石；buildings 房子、帐篷、营火、路灯、喷泉、箱子，以及按材质种类加木纹 / 石纹的画法；props 家具和农作物；room 小屋室内；post 后期），预览页 `game/kit3d.html`。地形、植物、建筑、家具、农作物、室内、对战舞台、6 只宠物和主角已是真 3D；居民、焰尾狐人形、码头、飞艇、吊桥还是 2D 立牌。**宠物和人物模型由 AI 用 Blender 脚本建**（负责人 2026-11-14 定）：`tools/blender/`（`blender -b -P tools/blender/build.py -- <名字>` → `game/assets/models/<名字>.glb`，Blender 便携版在 `D:\ClaudeTools\blender\`），`kit/pets.js` 负责加载和动作；改造型改脚本，不要手改 GLB。**2026-11-14 起角色模型改用 Tripo 生成**（代码建的角色太圆润，负责人否决）：AI 可用命令行 `tripo`（已登录国际站，花积分前要负责人明确同意）；负责人在网页上按 `docs/16_建模任务包/任务清单.md` 做模型和绑骨骼，做好的放 `完成的模型放这里/`，AI 用 `tools/blender/cleanup.py`（无骨骼）或 `cleanup_rigged.py`（带骨骼和动作）整理后放进 `game/assets/models/`。地面高度只影响画面，行走格子不变。对战：`World3D.updateBattle` 按 `BattleScene` 的 2D 布局把宠物放到 3D 舞台上，规则和界面不动。负责人 2026-11-13：先把我们自己的地图做精细，AI 图片转 3D 和贴图（T55）因额度暂缓。**新功能继续写在规则层，不要绑死在 2D 画法上。**
- **美术（T53，2026-11-11）**：出图包 `docs/13_出图包/` 的 113 张已全部交付并接入游戏（`tools/art/normalize.py` 处理 → `game/assets/world|items|npcs|pets|crops|furniture|tiles/`，总表 `game/src/data/art.js` 由脚本生成，BootScene 加载后同名临时图自动跳过）。标题页插画不用；灯塔、首领、第 2 章素材已处理等 T48 / T50。
- 已完成：方向确认；知识库搭建；引入游戏开发 skills；冒险探索、捕捉、宠物养成、商业化设计（开工图 v0.4、`docs/06`–`09`）；参考视频笔记；风格示例图入库。
- 宠物名单（2026-11-08）：橡果刺猬（森）、航海鲨（水）、冰蓝小狼（水）、月影狐猫（暗）、星星熊仔（光）、焰尾狐（火）及其人形态（化形）全部定稿并抠图（`game/assets/pets/`，7 张待机图）。素材处理脚本和用法见 `tools/art/README.md`（抠图 `cutout.py`、无缝地块 `seamless.py`）。草地地块 `game/assets/tiles/tile_grass.png` 和 3 个物品图标 `game/assets/items/` 已入库，草地已用在游戏里。属性 5 种：森水火光暗。
- 美术原创要求：出图不上传他人角色图；新图要和负责人提供的原截图并排对比原创度。抠图用 rembg（isnet-general-use 模型），已装在负责人电脑的 Python 里。
- 等负责人：手机实测 T02；看一眼游戏里的新草地确认 T17；通读 07、08。
- 参考游戏对照（2026-11-09）：`docs/11_参考游戏对照.md`；已完成 ① 饥饿放慢、② 好感节奏。参考资料库：`docs/参考资料/拆解/`（四款游戏流程拆解；wiki 原文只放本地 `docs/参考资料/wiki原文/`，不进仓库）。
- **完整流程 v0.3（负责人 2026-11-09 已确认）** `docs/12_完整流程.md`：A 点亮群岛 + B 研究员星级 + C 复兴小镇三条线，逐步解锁、防臃肿（12 第 2.1 节五条规矩）；首发序章 + 第 1–2 章；首发轻社交（T51，M5）。开发顺序：T45 野外扔网 + 战斗加速 → T46 图鉴调查 → T47 收集包 + 研究所 → T48 头领 + 灯塔 + 目标面板（第 1 章闭环，M6）→ T49 扩建地 → T50 沙丘（M7）→ M5。手游参考见 `docs/参考资料/拆解/手游参考.md`。 **T45 已完成（待验收），下一个 T46 图鉴调查 + 研究员星级。**
- 下一步：M4 开发已完成，等负责人验收和手机实测（T18）。之后：T43 宽屏适配与大字号（配合 T41 手绘界面零件）、M5 商业化与上架准备。居民立绘、进化 / 异色立绘、界面零件等负责人出图后替换。试玩（T09、T26）等负责人安排。
- 工作副本：负责人电脑 `C:\Users\1\Desktop\lingmu-survival`（Windows，VS Code 本地会话）；云端会话也用同一个 GitHub 仓库。

## 文档索引（有效规则以这里为准）
| 文件 | 内容 |
|---|---|
| `docs/00_开工图.md` | 玩法循环、需求 R-ID、系统 S-ID、首版范围、里程碑、未决策项 |
| `docs/01_美术风格指南.md` | 风格示例要点、配色、UI 组件规范 |
| `docs/02_宠物战斗与数值.md` | 宠物、技能、属性克制、公式与演算例子 |
| `docs/03_素材规范.md` | 美术交图要求、命名、尺寸 |
| `docs/04_研发待办.csv` | 任务 T-ID、依赖、完成标准、状态（UTF-8 BOM，可用 Excel 打开） |
| `docs/05_开发日志.md` | 每次会话做了什么、决策和变更记录 |
| `docs/06_远征与生存.md` | 制作、生存状态、倒下与失物包、夜晚雾怪与光照、远征岛随机生成 |
| `docs/07_宠物养成.md` | 进化、资质与升星、性格、技能学习、羁绊、异色、装扮 |
| `docs/08_商业化设计.md` | 付费原则（不卖数值）、货币、商品、活动、广告、国内上架清单 |
| `docs/09_AI出图提示词.md` | GPT Image 出图流程、风格段落、第一批素材提示词 |
| `docs/10_手游适配评估.md` | 当前玩法作为手游的逐项评估、必须改 / 要验证的事项和顺序 |
| `docs/17_用Unity看游戏.md` | 负责人用 Unity Hub 打开游玩副本、操作说明 |
| `docs/18_游戏体检与界面升级计划.md` | 2026-11-20 体检（死路 3 处、战斗越打越拖、四叶草后期无消耗、内容量）和界面升级四步计划（GPT 出图 / 审稿 + AI 实现） |
| `docs/19_界面正式版清单.md` | 2026-11-21 第一个测试版要的界面：参考图控件对照、每张地图的界面（P0 / P1）、"暖云手绘"零件包约 75 件（第一版"云海木作"太厚重已弃用）、逐屏改版顺序 |
| `docs/参考资料/风格示例/` | 负责人的 7 张风格示例图（画面和 UI 的标准） |
| `docs/参考资料/README.md` | 外部资料说明（资料包原件不入库） |

## 技术约定
- **2026-11-14 起主线是 Unity（`unity/`，见上面「当前状态」）。下面关于 Phaser 网页版的约定只适用于 `game/`。**
- 引擎：Phaser 4.2（网页），库文件放进仓库本地引用，不依赖 CDN。后期用 Capacitor 打包安卓/iOS。
- 视角：2.5D 固定 3/4 俯视角手绘风，按网格摆放；不做真 3D（2026-11-08 负责人看过实时 3D 方案后再次确认）。
- 手工地图用整张背景；随机远征岛用拼接地块 + 摆件（见 `docs/03_素材规范.md`）。
- 战斗：探索中的危险（夜晚雾怪）是即时的，宠物对战是回合制。
- 随机生成用固定的伪随机算法 + 种子，同一种子必须生成同一座岛；存档只存种子和变化记录。
- 逻辑分辨率 960×540 横屏，FIT 缩放；触屏为主（左下虚拟摇杆、右下动作按钮），键盘为辅。
- 内容（宠物、技能、作物、物品、NPC、任务）写成数据文件，不硬编码在逻辑里。
- 存档：localStorage，带 `version` 字段和迁移函数，保留上一份备份。进度唯一来源是 `game.session.state`（纯 JSON，不存属性等可现算的值）；HUD 数值镜像在 registry；场景用 `session.onBeforeSave()` 写回自己管的部分（如玩家位置），改了状态调 `markDirty()` 或重要时刻 `save()`。改存档格式时：`SAVE_VERSION` +1 并在 `MIGRATIONS` 加一步，旧步骤不改。对战、倒下动画期间 `session.store.block(原因)`。
- 代码目录：`game/index.html`（入口）、`game/src/main.js`、`game/src/config.js`（分辨率、配色、URL 参数）、`game/src/scenes/`（BootScene 加载与占位贴图、TitleScene 标题页与开局选宠物、PlayScene 世界（本体只有 create/update 调度，具体方法按主题放在 `scenes/play/`：world 建图碰撞、actors 角色宠物、night 时间夜晚、expedition 采集营火宝箱、flow 对战转场倒下引导、interaction 互动按钮，用 Object.assign 挂到 PlayScene 上）、UIScene 屏幕界面、BattleScene 宠物对战）、`game/src/systems/`（input 动作映射、rng 种子随机、petMath 宠物属性与战斗公式、save 存档读写与校验、GameSession 当前进度与自动存档、time 时钟昼夜与每日结算、survival 生命饱食与进食、inventory 背包增减、islandGen 远征岛生成与变化记录、travel 飞艇往返与倒下临时处理、crafting 采集制作与背包容量、battle 回合制对战与捕捉、party 队伍管理、night 雾怪与光源、camp 营火帐篷宝箱、explore 探索技能与仓库、guide 新手目标与提示、farm 农田与出货、petcare 喂食摸摸打工羁绊、daily 每日任务、growth 进化升星技能书化形、town 小镇居民任务商店、progress 扩建与修桥、house 小屋布置家具、stealth 发现条与野外扔网）、`game/src/data/art.js`（真图贴图表，脚本生成）、`game/src/ui/`（widgets 木框奶油色组件与矢量图标、PanelStack 面板栈、panels 演示面板、VirtualJoystick）、`game/src/data/`（pets、skills、natures、elements、items、recipes、crops 作物与出货价；物品 ID 统一 `item_xxx`，宠物喜好食物也用它）、`game/assets/`、`game/vendor/phaser.min.js`（4.2.1，MIT）。无构建步骤，原生 ES 模块。
- 占位图都在 BootScene 里用 canvas 画（主角、树、石头、云、影子），正式素材到位后换成图片，键名不变。
- 两层场景：PlayScene 只管世界；UIScene 叠在上面，放 HUD、摇杆、互动按钮、提示条、面板。两层不互相调用，只通过 registry（共享状态：day、clock、hp、hunger、clover、uiModal 等，HUD 监听变化自动刷新）和 game.events（`toast`、`interact-available`、`action-pressed`）通信。
- 文字一律用 `widgets.js` 的 `text()`（最小字号 14，手机上约 10 像素；新界面正文尽量 16+）。新系统里玩家完成的关键动作要 `guide.bump(state, 计数名)`，引导和以后的每日任务都读这些计数。
- 界面按钮一律用 `widgets.js` 的 `makeClickable`：按下和松开都在同一个按钮上才算点击，防止关弹窗时误触下面的按钮；面板关闭后 150ms 内忽略点击。触控区域 ≥ 44、HUD 离屏幕边 ≥ 24，自动检查会验证。
- 美术素材未到位时用代码绘制的占位图，素材到位后替换，不改逻辑。AI 原图放 `art/raw/`（不提交），处理后放 `game/assets/`。
- 任何付费点都要对照 `docs/08_商业化设计.md` 第 1 节原则（不卖数值、不卖惩罚豁免）。

## 工作规则（来自负责人提供的《AI 游戏开发资料包 v1.2》方法）
1. 需求、系统、任务分别用稳定编号 R01 / S01 / T01，变更时保留编号，删除的标记「取消」并写原因。
2. 结论标注来源：「用户已确认」「计划已批准」「建议」「待验证」。不要把建议写成已确认。
3. 任务状态只用：待澄清、待开始、执行中、待验收、已完成、阻塞、取消。
4. 没有实际运行验证不能标「已完成」，只能标「待验收」；记录验证环境和证据（截图、操作步骤）。
5. 执行任务按五项任务卡：期望结果、工作范围、边界与批准、完成标准、验证与汇报。
6. 规则改动要同步检查：需求、系统分案、数据、任务、存档兼容、验收。
7. 每次会话结束前更新 `docs/05_开发日志.md` 和本文件的「当前状态」。

## 运行与验证
- 本地运行：`python -m http.server 8000 --directory game`，浏览器打开 `http://localhost:8000`。URL 参数：`?debug=1` 显示帧率、格子坐标和时钟，`?seed=数字` 换一座占位岛，`?timescale=60` 时间加快 60 倍。
- 逻辑检查：`cd tools && node logic-test.mjs`（不开浏览器，核对文档里的演算例子和验收用例；纯规则代码放 `systems/`、`data/`，不能引用 Phaser）。
- 长时间游玩测试：`cd tools && node soak-test.mjs [天数] [开局宠物 acorn|shark|fox]`（从标题页真实开局，默认 fox）（默认 6 天，真实游戏里连续玩，检查存档、数值、泄漏、报错；大改后跑一次）。
- 自动检查：`cd tools && npm install && node smoke-test.mjs`。主流程用 `?demo=1`（跳过标题页、6 只宠物的演示开局），最后另开一个干净浏览器测标题页和选宠物。用本机 Edge（playwright-core，不下载浏览器）以 844×390 手机横屏 + 触屏打开游戏，测加载、缩放、键盘、触屏摇杆、岛边碰撞、互动、按钮、竖屏提示、报错；截图在 `tools/out/`（不提交）。**改完代码都要跑一遍，并看截图。**
- 夜色与光：PlayScene 的 `tint` 是 MULTIPLY 混合的 RenderTexture，每帧 `clear → fill(夜色) → erase(光刷, 每个光源) → render()`（Phaser 4 的 RenderTexture 要调 `render()` 才生效）。光源来自 `night.lights()`：`this.fires`（家园是固定营火；远征岛每帧由 `updateFires` 从存档 `expedition.fires` 里还在烧的营火算出）+ 玩家身边的光。要在夜里看得见的东西（雾怪、预警圈）深度设在 8500 以上。
- 互动按钮：PlayScene `setActionVerb(动作名)` 发 `interact-available(ready, verb)`，UIScene 把按钮文字换成动作名；新增可互动的东西时在 spots 里写 `verb`。
- 时间：PlayScene 每帧调 `GameClock.advance()`，时钟写回 state 和 registry；每 10 游戏分钟发 `time-tick`，阶段变化发 `phase-change`，结算后发 `day-summary`。新系统要在每日结算里做事，就在 `time.js` 的 `SETTLEMENT_STEPS` 对应步骤里填，别另起结算。
- 地图：PlayScene 按 `state.player.area`（home / expedition / town / house）建图，换地图就改存档再 `scene.restart()`。Phaser 的场景对象重启时会复用，**create()/init() 开头要把上一次留下的字段清空**（已踩过三次坑：帐篷提示、HUD 图标、对战结算面板）。存档前的位置钩子只在「存档里的区域 = 当前地图」时写位置，否则转场时会把旧地图坐标带到新地图。远征岛只存种子 + `expedition.changes`（collected / chests / pets 编号）。
- 对战：PlayScene.startBattle 暂停自己和 UIScene、挡住存档和时钟，launch BattleScene；BattleScene 结束时调 finishBattle 一次提交，发 `battle-end`。测试里设 `window.__battleFast = true` 加快动画；BattleScene 有 `debugBattle()`、`findTarget()`。
- 测试钩子：PlayScene 的 `debugState()`、`teleport()`、`findClearRun()`、`debugAdvance(分钟)`、`travelTo(种子)`、`goHome()`；UIScene 的 `debugUi()`、`findTarget(按钮名)`。`window.__game` 是游戏实例。

## Git
- 开发分支：`claude/sweet-mccarthy-tbgtnu`。仓库是**公开**的：不要提交第三方资料原件、未授权素材或任何密钥。
