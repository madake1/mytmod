# 架构约定

采用一个模组项目，按功能分目录。目前规模不需要多程序集、依赖注入容器或通用框架。

## 当前边界

| 模块 | 负责 | 新增代码不应承担 |
| --- | --- | --- |
| `Content/UI` | 渲染、交互、结果展示 | 直接扣货币、生成掉落、拼接网络包 |
| `Common/Gacha/GachaWorkflow` | 一次抽卡的流程入口 | 控件绘制、网络包字段解析 |
| `GachaService` | 抽卡品质、奖池选择、更新计数 | UI、网络发送 |
| `GachaSystem` | 加载地图机器配置、位置查询 | 概率判定 |
| `GachaPlayer` / `GachaMachineData` | 玩家状态与存档适配 / 每台机器数据 | UI 和掉落生成 |
| `Common/Networking` | 协议、发送、接收适配 | 把客户端声明当作服务器事实 |
| `Common/WorldRules` | 世界限制钩子 | 依赖抽卡 UI 才启用冒险保护 |
| `Common/UI` | 界面打开时的暂时交互限制 | 作为世界保护的唯一实现 |
| `Common/Loot` / `Shops` | 怪物掉落 / 商店规则 | 承担抽卡与存档逻辑 |
| `Content/Items` | 物品属性、使用行为和贴图 | 承担完整游戏流程 |
| `Data` | 地图坐标与卡池数据 | C# 业务逻辑 |

已拆开 Mod 入口和包处理、界面和扣费流程、协议枚举和发送器、算法和结果模型、玩家存档适配和数据、扭蛋机方块和放置物品。已移除 UI 中写入 `.cursor/debug.log` 的临时诊断代码。

现有调用链是 UI → GachaWorkflow → GachaService → GachaRequest → 奖励效果；这是保留原玩法的过渡结构。GachaService 仍依赖 Terraria.Player、Main.rand；GachaEffects 仍同时处理生成物品和出金通知。后续应在真正需要单元测试/联机时，把随机源、奖励发放、显示通知逐步抽成明确边界，避免一次造出大量空接口。

## 兼容性约束

- 内部模组名 `madake1`、内容类名、本地化键和存档字段保持不变。移动 C# 类时同步检查自动加载资源路径。
- 现有物品/方块贴图保留在原路径。`Content/Items/Tiles` 是有意保留的兼容路径；将来迁移到 `Content/Tiles` 应同步迁移贴图或显式覆盖 Texture。
- JSON 已从 `Sets/GachaConfig.json` 移到 `Data/Gacha/GachaConfig.json`，加载入口同步更新。
- 机器用配置中的稳定 `machineId` 作为存档键，`mapId` 限定所属地图，`displayName` 是可修改的地点名称。`placeOnWorldLoad` 的内置地图机器在 `PostWorldLoad` 放置，因此交付 `.wld` 只含原版地形。移动机器或改名时保留 `machineId`；已游玩世界的旧机器方块需另行清理。
- 网络编号保留 0/1/2；未新增服务器权威抽卡协议，不声称兼容性或联机安全已经经过游戏验证。

## 增加功能的方法

新增武器放入对应 `Content/Items/Weapons` 分类，贴图同目录，名称/说明进入 Localization。新增卡池首先修改 Data；目前自定义奖励短名仍需登记到 ModItemMap。新增全局规则放入 Common 下对应功能目录，不再恢复 Sets、utils、tools 这种混合职责目录。

地图文件未来放 `Maps/`，配套地图 ID、格式版本、发行说明和恢复方式；关卡触发规则未来按需要增加 `Common/Progression`。这两个目录尚未创建，避免用空目录伪装已实现功能。

JSON 在加载阶段应最终校验物品存在、数量合法、蓝池非空、坐标/半径合法、机器 ID 唯一。当前加载器尚未达到该要求，详见开发计划。

## 任务运行时模块（PR #2）

- `Common/Data/AdventureCatalog`：目录加载、真实资源解析、引用校验及原子发布，不执行游戏任务或 NPC AI。
- `Common/Quests/Definitions`：纯条件/事件与通用阶段、稳定 objective ID 计数；不依赖 Terraria。
- `QuestRuntime`：服务端上下文、自动策略、入口条件、实际物品消耗和奖励；`QuestPlayer`：按角色/地图副本存档与会话；`QuestPackets`：v2 通用 ID/目录哈希同步及对话选择转发。
- `Common/Dialogue`：独立 JSON 节点/选项和单步导航；只调用 Quests 受控动作，不直接写任务或发奖。
- `Common/NpcBehavior`：真实角色注册、唯一生成、固定锚点和通用 NPC 外观/交互适配。任务服务不引用 PrototypeTraveler 或控制 AI。
- `Common/Regions`：tile 单位半开区域、底部中心锚点和服务器外→内检测；不保存任务状态。

旧 `TravelerQuest`、专属 `QuestProgress/QuestService/QuestDialogue` 和生成器已删除，新 JSON 框架是唯一执行路径。AdventurePlayer 保留水晶及旧任务兼容读取；旧 AdventureState 不写新 QuestPlayer。完整格式与时序见 [JSON 指南](QUEST_JSON_GUIDE.md)，实际验收矩阵见 [任务验证](QUESTS.md)。


## HUD / 菜单 / 可选商店扩展

- `Common/UI/QuestHud` 只渲染目录与只读 `QuestPlayer.ReadCurrent`，展开/滚动状态仅存在客户端 UI；不创建任务记录、改目标、加任务包或存档。
- Dialogue 通过条件路由别名导航到单个节点；`complete: true` 明确标记剧情事件。只有受控任务动作调用 QuestRuntime，openShop 调用独立 ShopService；普通导航不会隐式完成剧情。
- `Common/Shops/ShopDefinition` 是独立 JSON 定义；`ShopService` 管可选入口授权、原版 UI 商品展示与服务端会话/购买事务。NPC 通用外观适配只提供空商店渲染入口；无 JSON openShop 即没有可访问商店。任务不调用商店，商店通过通用谓词查询个人解锁，不直接修改任务进度。
- 商店全目录加入原子发布、资源/引用校验和配置哈希。stable 原版交易回调仅本地执行，因此该回调始终取消本地交易；独立 ShopPackets 的 9/10 包只请求服务端购买及接收店会话。商品、固定价格、扣币、找零、背包空间和发货由 ShopService 统一判定；原版库存同步仍保留既有信任边界，不能视为全游戏反作弊。


HUD 输入迁入 UpdateUI，与绘制共用 Row 的逻辑坐标/文本边界；鼠标通过 UIScaleMatrix 逆变换一次，折叠只在更新按下沿改变。商店会话放在每玩家 ConfiguredShopPlayer 的连接态，不存档、不塞入 QuestPlayer；token 每笔消耗轮换。单人和联机共用克隆库存规划后提交的购买服务，客户端原版商店仅负责展示与触发请求。具体菜单结构仍在 JSON，统一事务轮播并显式返回，任务状态变化后停留原任务页。
