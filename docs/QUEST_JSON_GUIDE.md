# JSON 任务与对话编写指南（运行时 v1）

所有 `Data/Quests/**/*.json`、`Data/Dialogue/**/*.json`、`Data/NPCs/**/*.json` 、`Data/Regions/**/*.json` 和 `Data/Shops/**/*.json` 随模组打包；在 `PostSetupContent` 整体解析并验证，失败会中止模组加载并报告文件和 JSON 字段位置，不运行半个目录。修改后必须重新构建并重载游戏，不支持热更新。

JSON Schema 在 `schemas/`；任务文件引用 `quest.schema.json`，其他目录分别引用 dialogue/npc/region/shop schema。Schema 校验结构，C# 加载器另核对真实游戏资源、重复 ID、所有跨目录引用、前置循环及互不相容的事件组合。不存在的 vanilla/mod 物品或 NPC 资源会报错，不能映射成类型 0。最多 256 个任务、总计 256 个目标以限制网络包大小，每个列表至多 128 项。

## 仅改 JSON 的实际例子

`traveler-supplies.json` 是游戏正在使用的旅人任务。保持 ID `prototype-traveler.supplies.v1` 和目标 ID `gel`；将 objectives[0].count 从 10 改为 20、rewards[0].item 改为 `madake1/YuanShi`，重新打包后就是 20 凝胶兑换 3 原石，不需要改服务、玩家字段、对话或协议。对话文本的 required/count/rewards 占位符会读取同一份定义。

本轮已用上述 JSON 变体在真实 tModLoader 隔离世界内运行测试：通过 JSON 对话动作接取，实际背包分批扣除共 20 个凝胶，实际生成 `madake1/YuanShi ×3`，并验证重复领奖不再次生成物品。测试完成已恢复正式配置 10 凝胶、3 瓶弱效治疗药水。此验证是引擎内自动集成测试，**不等于图形客户端鼠标操作或双客户端实测通过**。

新增任务可复制现有 JSON，改稳定 ID、条件、目标、入口及奖励。使用已有类型时不改 C#、网络或玩家专属字段。新增角色外观仍需一个 `ConfiguredCharacterNpc` 类型和素材；新增此类角色不是“只增加任务 JSON”的范围。

## 任务字段

| 字段 | 含义 |
| --- | --- |
| version | 配置格式 1，与网络版本分开 |
| id/name/description | 稳定 ID、显示名、描述；ID 限小写字母数字及 `._-`，1～80 字符 |
| scope | 必须 personal；world 尚未实现，加载器明确拒绝 |
| prerequisites | 纯谓词 all/any 树；Locked/Available 按当前前置派生，不写新阶段 |
| triggers | autoAccept（显式布尔）及 condition；手动接取同样必须通过此条件 |
| objectiveMode | all 或 any；空目标在两种模式下均于接取后立即 Ready |
| objectives | 每项 id/type/target/count；delivery 另必填 delivery 入口条件 |
| completion | autoClaim（显式布尔）及 condition，可组合可信事件和实时谓词 |
| rewards | item/count 数组；正整数，不能超过该物品 maxStack，多个栈请拆条目 |
| dialogues | 可选对话 ID 引用，只做引用校验，不自动打开或递归执行对话 |

阶段数值仍为 0 未接取、1 Active、3 Ready、2 Claimed。all 持久化各目标计数；any 第一条达标后 Ready 锁定当时所有实际计数，其他分支不伪造为达标。Ready/Claimed 读档保留原各目标值，仅截断到合法上限，不补全未走分支。

`delivery` 示例：

```json
{"id":"gel","type":"delivery","target":"Terraria/Gel","count":10,
 "delivery":{"type":"npcInteraction","target":"prototype-traveler"}}
```

该入口只允许服务端已验证的旅人交互上下文；不能在任意地点或另一个 NPC 处交付。completion 同样显式要求旅人交互；对话里的 deliver/claim 动作没有越权通道。发布 NPC 与交付/结算 NPC 可以不同，由各自条件配置。

## 谓词与事件

谓词（prerequisites、对话条件只允许这些）：

- always：无条件，替代被禁止的空 all/any。
- questCompleted：target 为已领取任务 ID；questStage：target 为任务 ID，count 取 0/1/2/3，用于对话筛选。
- bossDefeated：target 为 `eyeOfCthulhu`，查询世界历史击败标记，不等价于接取后的击杀事件。
- inventory：当前主背包/快捷栏 0～57 槽的物品数量。
- held：当前选中手持物品数量。
- equipped：功能装备 armor[0..9]（含头/身/腿及功能饰品，不含外观槽）；套装写多个 equipped 的 all。
- region：玩家中心当前是否在配置区域。

物品谓词 target 采用 `Terraria/Gel` 或 `madake1/YuanShi` 一类 `Mod/Name` 资源 ID，count 必填；不隐式扣物品、不永久记忆持有/装备。

离散事件（triggers/completion 可用，objectives 可持久记录）：

- npcInteraction：稳定角色 ID；服务端验证真实实例类型、角色、玩家存活及 160 像素距离。
- regionEntered：区域 ID；服务端每 15 tick 比较外→内，入图位置只建立基线，不伪造进入。狭窄区域高速穿越可能在采样间隔内漏掉，不用于精确碰撞触发。
- kill：怪物资源 ID，独立于角色注册表；GlobalNPC.OnKill 在服务端对 playerInteraction 标记的存活玩家计数（参与伤害），不自动算历史击杀；目标中支持按怪物累计。
- dialogueCompleted：对话 ID；仅成功执行带 `complete: true` 的选项时产生，允许同时 next 返回菜单。默认 false；拒绝、返回、接取/交付/领奖和无 next 都不会隐式完成剧情。只在指定的剧情结束/闲聊结束选项标记。

all/any 不记忆历史事件。一次分发只含一种事件及一个 target；`all` 强制两种不同事件同时成立会被诊断拒绝，要先后事件请写持久 objectives。组合 any 可以在一个谓词成立时为真；不要误以为所有分支必须有事件。

调度顺序：

1. 可信 hook/空间验证创建本连接内递增序号；客户端不能上传目标事件或奖励。
2. 自动接取先评估未接取任务的前置与 triggers；接取事件不计入新任务目标，同次分发也不自动领奖。
3. 已接取任务累计本次事件的目标，达到 all/any 时 Ready；本次事件允许立即满足已存在任务的 autoClaim 结算条件。
4. 手动交付只扣主背包，不自动领奖。手动领奖是下一次确认点击，会生成新的已验证 NPC 交互上下文。
5. Ready 的历史目标不回退，结算每次重查实时条件。失败仍 Ready；NPC 结算可重新点击/打开，区域结算可离开再进入，实时 autoClaim 则在后续 tick 重试。
6. 自动谓词在首次入图调度就检查已满足状态；只对未接取任务尝试，持续满足不重复重置。事件序号在当前运行实例去重；读档新序号不接受客户端历史目标事件。

autoAccept/autoClaim 必须显式配置。仅有 completion 满足不会绕过 Ready；手动接取/交付/领奖必须有一个 JSON 对话白名单动作，或由显式自动策略调度，没有任意任务执行包。

## 对话与角色

对话 JSON：id、character、start、nodes。每节点 id/text/condition/options；每选项 id/text/condition、可选 next 和 action。原版 NPC 对话最多两个按钮，因此每节点最多两选项。进入时首选 start（条件成立时），否则按配置顺序选择首个成立节点；点击后的 next 也是优先候选，条件不成立时回到首个有效节点。

动作允许 accept、deliver、claim、openShop；引用稳定 quest ID，deliver 另指定 objective ID。对话只调用任务服务，不直接改存档或发奖。next 只在一次有效玩家点击后跳转一次，任务引用对话不会反向执行，因此允许普通导航环但没有递归执行环。

文本支持 `{name:任务ID}`、`{rewards:任务ID}`、`{required:任务ID:目标ID}`、`{count:任务ID:目标ID}`。它们是固定替换，不是脚本语言。`traveler-chat` 的 smalltalk 节点条件为 always，无任务动作，展示与任务无关的闲聊。

NPC JSON：稳定角色 id、真实 NPC 类型资源 npc、anchor、dialogue、name；一种 NPC 外观类型只注册一个角色。实体只负责外观和交互，NpcBehavior 负责服务器唯一生成与固定位置，Quests 不控制 AI。第二 NPC 的 ExampleMod 素材来源和 MIT 许可见 `licenses/ASSET_SOURCES.md`。

Region/anchor JSON 使用 `map: madake-adventure` 和 `units: tiles`；区域矩形为 `[x,x+width) × [y,y+height)`，玩家中心坐标先按 16 pixels/tile 比较；锚点 x/y 是 NPC 底部中心。仅适用于匹配地图，世界边界外不生成/触发，锚点上下 -10～+30 tile 查找最近可站立实心地面，无安全位置时不生成。位置不是 player-relative；不实现寻路、跟随或攻略活动。

## 示例玩法

- 旅人补给：旅人接取、交付和领奖。
- `sample.region-tour.v1`：出生点东侧区域（4209～4221、440～460 tile）真实进入后自动接取，无目标即 Ready，在测试补给员处结算。
- `sample.after-supplies.v1`：拜访已领取后，手持木剑、穿三件木盔甲自动接取；与旅人完成闲聊或接取后参与击杀蓝史莱姆任一完成，手持木剑向补给员领奖。两分支计数单独保存。

## 兼容与边界

旧 `AdventurePlayer.worldProgress` 的任务字段只做兼容读取，在入图时按任务 ID 导入新 `QuestPlayer.questWorlds`。旧 count 映射到该定义首个 delivery objective（旅人为 gel）；旧 2/3 将该旧 delivery 目标视为已达标，新记录存在时优先，不再次导入。其他旧任务字段保留兼容；旧 AdventureState 不能覆盖新任务进度。

任务协议包号 6/7/8 已从未发布草稿 v1 升级到 v2：头包含版本、完整目录 SHA256 和地图 scope；数据为任务 ID、阶段、objective ID/计数，动作仅提交 NPC/对话/节点/选项与菜单修订号。旧草稿客户端或配置哈希不同会被拒绝，需要双方重建安装同一模组。非任务 0～5 包号及格式不变。

角色存档首次入服仍被信任一次，不能防离线改档、回档、重连上传伪造阶段或发奖与保存间断线造成重复；原版背包同步也不是防作弊库存。没有服务器持久账号台账，不宣称严格防刷。共享任务归属与参与奖励尚未确定，world scope 拒绝加载，暂不实现共享主线/Boss/攻略活动。


## 极简任务 HUD

左侧从屏幕高度约 40% 开始显示 Active/Ready；仅原生字体黑描边文字，没有背景、边框或进度条。任务名金黄；展开后的描述/目标白色，待结算提示绿色。点击任务名展开/折叠，刷新按任务 ID 保留状态；换地图/角色清理。领取即移除，背包打开、非冒险图、无当前任务时隐藏。文字自动换行，最多占至约屏幕高度 90%，超出后在文字处滚轮，或点击底部页数循环翻页。仅文字矩形占用鼠标。

HUD 通过 `ReadCurrent` 读取现有同步状态；不调用创建进度的方法、不新增任务包/存档。谓词和对话占位符也改为只读查询。交付显示实际累计交付数，绝不是当前背包数量；any 显示所有真实分支计数，未完成分支仍为 0；空目标仍显示结算条件。

目标默认按 type + 本地化资源名称生成（交付、击杀、交谈、区域进入、完成对话）；结算按条件树生成“且/或”、角色配置名称、区域 ID/坐标、数量。可选 `objectives[].text` 覆盖目标标签；HUD 仍追加实际 `当前/要求`，不要手填数量。可选 `completion.text` 覆盖结算说明；省略时直接从条件生成，避免定义改数量却漏改文字。这两个字段仅显示，不改变判定，非空且最长 2048 字符。

## 多轮剧情、任务菜单与链

旅人补给关闭 autoAccept：菜单“补给委托”→介绍→缘由→数量与奖励→明确同意，最后一个选项才 accept；任意中断/拒绝不接取，重新打开从菜单进入。旧稳定任务 ID、gel objective 和旧存档迁移不变。

每节点仍最多两个按钮。可选 `routes` 将导航别名映射到有序的节点 ID 数组，例如：

```json
"routes": {"supplies": ["supplies-0", "supplies-1", "supplies-3", "supplies-2"]}
```

`next: "supplies"` 只选择数组中首个条件成立的**节点**，然后停下等待玩家；数组非空、目标必须存在、别名不可与节点同名。不能指向另一个 route，不执行递归路由或动作。全部不成立则回 start。start 本身必须是节点。用互斥 questStage 条件区分未接/进行中/待结算/完成；主菜单只导航，不依赖“首个可用任务”的全局顺序，因此多任务不会互相遮蔽。

本轮共六个 JSON 任务：

| 角色/入口 | 任务与关系 | 操作路径 |
| --- | --- | --- |
| 旅人 | 原补给 `prototype-traveler.supplies.v1` | 补给委托；三轮后确认接取；同角色交付/领奖 |
| 旅人 | 独立 `sample.traveler-patrol.v1` | 其他事务→路途见闻；接取后与补给员交谈，再找旅人领奖 |
| 旅人 | 后续 `sample.traveler-followup.v1` | 补给已领取→其他事务→后续与闲聊→旅人的谢意；零目标手动领奖 |
| 区域→补给员 | 原 `sample.region-tour.v1` | 区域自动接取，补给员主菜单拜访结算 |
| 装备→补给员 | 原 `sample.after-supplies.v1` | 拜访后木套木剑自动接取，旅人闲聊结束或蓝史莱姆任一目标，补给员其他事务→战斗准备 |
| 补给员 | `sample.quartermaster-stock.v1` | 拜访已领取→其他事务→备货与商店→备货任务；交付木材并领奖 |

任务已完成仍有感谢对话、闲聊、返回菜单和其他事务。NPC 仍只关联一个对话入口，无任务字段；新增的三条任务不增加 C# 专属字段/处理器或网络格式。

## 独立可选商店（单人 / 联机）

`Data/Shops/quartermaster.json` 是最小示例：

```json
{
  "id": "quartermaster-supplies",
  "currency": "coins",
  "unlock": {"type": "questCompleted", "target": "sample.quartermaster-stock.v1"},
  "products": [
    {"item": "Terraria/LesserHealingPotion", "price": 100},
    {"item": "Terraria/Torch", "price": 25}
  ]
}
```

price 是铜币单位的固定单价整数 1..100000000；不参与原版幸福度/优惠卡折扣，商品提示会显示实际固定售价。仅原版钱币，不支持原石或自定义货币。每店 1～38 个不同商品；unlock 可省略（always），只能写谓词，不能写事件。所有商品/解锁任务/对话商店引用随目录原子校验并计入 SHA256。修改需重建/重载，服务器和客户端安装相同模组。

对话使用 `"action": {"type":"openShop","shop":"quartermaster-supplies"}`。该动作只有 type/shop；任务动作仍用 quest，objective 仅用于 deliver。商店配置不持有 NPC/对话 ID，任务不持有商店 ID，入口关系由对话动作定义。服务端重查真实角色、存活/距离、对话白名单节点及选项条件、个人 unlock；隐藏按钮不是授权。

### 购买行为

补给员事务目录依次为拜访、战斗准备、备货、商店、闲聊；完成备货并领奖后进入“补给商店→购买补给”。旅人没有商店入口。单人及联机使用同一个原版商店窗口，**每次点击购买一个，直接进入背包**，不挂在鼠标上；长按不自动连买，松开再点击。钱币仅来自随身背包/钱币槽（库存 0～57），不读取存钱罐/保险箱/虚空袋；商品只能放入普通背包 0～49，找零优先钱币槽。没有钱或容不下商品/找零时全部不变。不支持出售/买回。

商店图示由 NPC 通用适配填入；`CanBuyItem` 始终取消原版本地交易。单人直接调用购买服务；联机客户端只能发送商品序号、NPC/商店 ID 和一次性会话 token，不能传价格、数量、奖励资源或解锁状态。服务器从 JSON 取单价/商品，每次校验身份绑定、地图 scope、会话、存活/距离、角色入口和个人解锁，先在克隆背包上规划扣款/找零/一件商品，再一次提交并同步库存。钱币计算用 long；商品数量由服务固定为 1。

服务端授权开店后签发连接内随机 token，每次已授权请求消耗并换新 token，即使余额/空间不足也不会复用旧 token；旧请求不能重放扣款发货。客户端同一时刻至多一笔等待购买，收到状态响应后才能再点；超时关闭本地商店，必须重新打开，不自动重试。会话一分钟无购买失效，离开距离、死亡、地图改变、断连或解锁不再满足也会拒绝/清理。重开店使旧 token 失效。响应只发给请求者；已断开的 socket 不发送。

协议新增 **9=ShopBuy、10=ShopState**，商店版本 1，头含配置 hash 与世界 scope；任务 6/7/8 v2 和原功能 0～5 保持格式。只有 Server 处理购买请求，只有 MultiplayerClient 处理商店响应；请求者取网络 sender，包内不接受玩家 ID。开店授权仍来自已验证的 Dialogue.Choose，不提供任意店开门请求。服务器只处理新 token 一次，客户端伪造 ShopState 不能在服务器发货。

### 信任边界与验收

这实现了商店自身的服务端权限/价格/扣币/发货路径，**不是服务器账号库存或全游戏反作弊**：原版角色背包仍接受客户端库存同步，离线改档、恶意重传旧库存及断线回档不能靠本模块彻底消除。购买中移动物品的网络竞争、断线重连与保存之间的幂等、两真实客户端交易尚需实际验收；不能把引擎内直接调用服务或处理包当作 socket 验收。不引入服务器全局物品拦截来破坏其他玩法。

## 交互修正：标题点击与单层事务目录

HUD 的可点击区是 `+ / −` 加任务标题**实际绘制的文字矩形**（标题换行后各行都可点），不是整块左侧区域；详情文字只拦截鼠标、不切换折叠。悬停显示“点击任务标题展开 / 收起”。输入现在在 UpdateUI 处理，物理鼠标只通过 UIScaleMatrix 的逆变换一次，与绘制共用文字布局；不再在绘制阶段根据可能已缩放的 Main.mouseX/Y 再除 UI 比例。输入按更新帧检测按下沿，避免绘制次数影响折叠；鼠标在 HUD 文字上时禁止物品攻击。

旅人事务目录：补给→路途见闻→旅人的谢意→闲聊；补给员：拜访→战斗准备→备货→商店→闲聊。每项固定**左按钮查看当前事务、右按钮下一项**，最后一项回第一项，正文有页数和当前任务状态。任务页固定“返回目录”回到该任务对应页；接取/交付/领奖后停留在该任务的新阶段页，不再跳到主菜单。没有条件满足的任务页会显示尚未解锁原因，而不是静默回主菜单。三轮补给确认和独立任务/跨 NPC 目标不变。

新增 `{status:任务ID}` 占位符显示未解锁/可接取/进行中/可领奖/已完成；它只读取当前状态和前置，不创建任务记录。目录全部由现有 JSON 节点/next/routes 实现，不加入 NPC 或任务专属 C# 菜单处理器。
