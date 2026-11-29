# JSON 任务编写指南：定义层 v1（第一小阶段）

> 当前交付范围：通用定义、严格加载器、纯状态机、Schema 和离线配置测试。`Data/Quests` 的 JSON 会随模组打包，但**尚未用于游戏任务调度**。现有旅人仍使用旧的旅人闭环。不能据此声称已实现“只编辑 JSON 即可在游戏里新增任务”。

产品确认来源：Issue #1 的 2026-11-29 补充任务。本阶段不进入共享主线、剧情 Boss 或攻略活动。

## 文件与编辑

每文件一个任务，可放 `Data/Quests/Main`、`Side`、`Romance` 等子目录；这些目录只组织文件，不隐含归属。全目录 ID 唯一，必须显式 `scope: "personal"`。`world` 保留但加载器会拒绝，不能擅自解释共享事件归属或奖励参与策略。

可复制 `Data/Quests/Side/traveler-supplies.json`。同目录 `after-supplies.json` 用前置、手持木剑、三件装备组合和接取后击杀展示第二个定义，无任务专属 C# 字段或包格式。**这不是第二 NPC/区域自动接取/对话组合的游玩验收示例**，这些适配仍待实现。

任务 JSON 的 `$schema` 指向 `schemas/quest.schema.json`，VS Code 可据此提供结构提示；运行时语义校验仍由 `QuestDefinitionLoader` 负责。修改配置后需要重建并重载模组，不承诺热更新。当前阶段的自动测试直接读源码 JSON；游戏内尚未注册目录加载。

## 字段

| 字段 | 语义 |
| --- | --- |
| version | 必须为 1，配置格式版本，非模组版本或网络版本 |
| id | 稳定存档键，1～80 个小写字母、数字、点、下划线或连字符，首字符字母/数字；发布后不要随意改名 |
| name / description | 非空显示文本，最多 2048 字符；当前定义层保留原文 |
| scope | 当前仅 personal |
| prerequisites | 已领取任务 ID 列表，全部满足才 Available；Locked/Available 派生，不额外存档 |
| triggers | autoAccept 必须显式布尔值；condition 为接取时检查的条件树 |
| objectives | 持久计数数组，id 是任务内稳定 objective ID；空数组合法，接取即 Ready |
| completion | autoClaim 必须显式布尔值；condition 每次结算重新检查，仅允许谓词树 |
| rewards | item/count 数组；物品发放属于服务端受控动作，不是条件查询 |
| dialogues | 可选对话 ID 列表，仅引用，不在加载或求值时执行对话 |

数组最多 128 项；数量 1～9999，必须是整数；额外字段、重复 JSON 属性、重复任务/objective ID 均报错。Schema 校验结构；全局重复 ID、物品/NPC/区域/对话引用和任务依赖循环由加载器校验。加载失败整体拒绝，不发布部分目录。诊断包含文件路径和 `$` 字段路径；JSON 语法错误另含行号和字节位置。跨任务引用和循环诊断定位到相应 `$.prerequisites[i]` 或条件树中的 `.target` 字段。

`DefinitionReferences` 由后续游戏目录注册适配器提供已解析资源 ID 集合；本阶段测试提供目录集合。加载器不会把未知物品静默映射为空物品。物品/NPC 资源键示例为 `Terraria/Gel`、`Terraria/BlueSlime`；角色键如 `prototype-traveler`。目前未实现游戏资源解析，不承诺任意类型名直接可用。

## 条件、事件和计数必须区分

条件树写作 `{"type":"all","conditions":[...]}` 或 `any`。禁止空组合，要无条件请显式 `{"type":"always"}`。组合不做历史记忆，也不执行动作。

实时/历史谓词：

- inventory、held、equipped：target 为物品键，count 必填。只查询当前持有/手持/装备；套装使用 `all` 加多个 equipped 条件。背包范围、功能/外观装备范围将在游戏适配时明确，不在纯定义层假设。
- region：target 为区域 ID，查询当前是否在区域。
- questCompleted：target 为已领取任务 ID。
- bossDefeated：当前仅支持 `target: "eyeOfCthulhu"`，是世界已击败的历史谓词，不等价于接取后击杀目标。

离散事件：npcInteraction、regionEntered、kill、dialogueCompleted。target 分别为角色、区域、NPC 资源或对话 ID；kill 的 count 必填，其他事件在条件树中不带 count。只允许出现在 triggers；completion 中禁止事件。它们只在可信 hook 分发的本次事件上下文中成立，不是每帧布尔值。`all` 的两个不同事件不能跨时间拼接；需要记忆时使用 objectives，而不是把先后事件塞进 all。`any` 中任意谓词已满足可以成立，即使没有事件。

持久 objectives 类型为 delivery 或上述事件类型，每个必须有 id/type/target/count。所有 objective 计数达标后 Ready；需要“当前仍手持/装备”的约束放 completion。delivery 只能由服务端扣物品动作调用，不能将查询背包等同于交付。目标计数按任务 ID + objective ID 建模，不新增每个任务专属字段。

事件调度契约：

1. 服务器产生当前连接内严格递增的 sequence，客户端不得提交 sequence/目标完成；事件 count 必须正数。
2. 未接取任务的旧击杀/交互不计入目标。
3. Accept 检查 prerequisites + triggers，先接取并锁住该事件序号；同一事件不会再计入刚接取任务的 objective。
4. Active 的后续事件累计目标；相同或更旧序号忽略，溢出计数截断至目标上限。
5. 目标完成后锁定 Ready，不因离开区域、放下物品回退；Claim 每次重新检查 completion，成功后为 Claimed。
6. autoAccept/autoClaim 是显式调度策略，不由纯状态机私自执行。后续调度器应在入图/读档后检查一次已满足的自动谓词接取，并只对未接取且满足前置的任务尝试接取；持续满足也不得重复重置进度。事件触发不得把读档时“已在区域内”伪装为外→内进入事件。

本阶段 sequence 去重只覆盖当前运行实例；重连/读档时由后续适配器重建可信序列，不把客户端历史当实时目标事件。结算发奖/扣物品必须在游戏服务端适配器中作为受控操作处理；纯状态机没有背包、网络和 AI 副作用。

## 存档与兼容

通用状态保留 `0=未接取、1=Active、2=Claimed、3=Ready`；`ObjectiveProgress` 接收稳定 objective ID 字典并做数量规范化。Ready/Claimed 的目标计数锁至定义上限，未接取记录丢弃旧计数；未知 objective 字段不导入当前定义。

尚未改动 `AdventurePlayer` 的旅人存档：后续迁移会把旧 Delivered 映射到 `prototype-traveler.supplies.v1` 的 `gel` objective。**当前两个状态机并存，尚未完成这项迁移。** 既有本地角色存档信任限制继续有效，不能宣称防改档/回档刷奖。

## 下一小阶段与未完成验收

- 游戏目录加载、资源解析、schema/目录哈希握手；通用任务 ID 网络和 AdventurePlayer objective 字典持久化，迁移旧 gel 计数。
- 独立 `Dialogue` 的 JSON 节点、条件、选项、后续节点和动作白名单；普通闲聊不依赖任务，动作不递归执行双向引用。
- `Regions` 的统一稳定区域/锚点定义，明确 tile/pixel 单位、半开边界、适用地图和外→内事件。
- `NpcBehavior` 的角色注册、唯一实体与生成/锚点配置；第二固定 NPC，不将 AI 放进任务服务。
- 将旅人真正迁移为运行时 JSON；两条前置任务展示区域自动接取、不同 NPC 结算、装备触发与对话组合。
- hook 接取后击杀与区域事件，服务端 whoAmI/scope/范围/动作校验；协议 0～5 不变，6/7/8 的草稿升级策略必须在接入时明确。
- 配置加载失败、旧存档迁移及地图隔离的游戏内测试，单人完整交互、双客户端、异常请求和水晶/抽卡/地图保护回归。
