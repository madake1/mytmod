# 配置化个人任务（Issue #1 / PR #2）

运行时只保留一套任务框架。旅人及另外两条测试任务已由 Data/Quests 驱动，独立对话、固定角色、区域和锚点由对应 JSON 目录驱动。旧 TravelerQuest、专属 QuestProgress/QuestService/QuestDialogue、旅人专属生成器均已移除；必要旧存档读取在 AdventurePlayer 与 QuestPlayer 之间单向迁移，不再执行旧任务逻辑。

配置规范、三条任务的玩法和网络/存档信任边界见 [中文 JSON 指南](QUEST_JSON_GUIDE.md)。自动集成测试通过不代表所有游戏验收已完成；本 PR 保持草稿。

## 可复现检查

```powershell
./scripts/Test-Quests.ps1 -TmlDirectory '<已安装 stable tModLoader 路径>'
./scripts/Test-QuestRuntime.ps1 -TmlDirectory '<同上>' -ArtifactDirectory '<仓库外 logs 目录>'
./scripts/Test-QuestRuntime.ps1 -TmlDirectory '<同上>' -ArtifactDirectory '<仓库外 logs 目录>' -Variant
```

Runtime 脚本会使用独立测试 mod `QuestRuntimeProbe`，在隔离世界中调用实际生产对话服务、背包、物品、区域和存档代码。正常模组包不包含 tests，普通玩家不会加载测试 mod。Variant 仅临时修改旅人 JSON 中 count=20 和 item=madake1/YuanShi，打包后 finally 恢复正式源文件，使用新运行目录和新玩家对象。不要把输出目录指向现有玩家/地图；脚本不会操作个人正常存档。

## 本轮实际结果（2026-11-29）

环境：tModLoader 2026.09.3.1 stable、Terraria 1.4.4.9、.NET SDK 10.0.403、游戏自带运行时 8.0.0。

- 通用定义/状态机测试：290 项断言通过。覆盖通用前置、all/any、事件上下文与不相容事件诊断、同一接取事件不计入目标、重复序号、空目标、Ready/Claimed 的 any 分支计数恢复、实时结算条件变化、非法资源/数量/重复目标等。
- 正式与变体真实引擎集成测试：各 31 项断言通过。实际 NPC 唯一生成、JSON 对话动作接取、4 个凝胶分批交付、真实 TagIO 往返、错误 NPC/距离、剩余凝胶扣除、真实奖励生成、旧菜单修订号重复领奖拒绝；区域跨界自动接取、装备前置、另 NPC 结算；普通闲聊事件完成 any 分支且未完成 kill 分支保持 0；旧 1/count、2、3 迁移，地图隔离和错误 scope 包拒绝。
- 核心 JSON 变体：只改 traveler-supplies.json，把 10→20，药水→madake1/YuanShi；重建包后上述引擎流程实际扣除 20 凝胶并生成原石 ×3。正式配置已恢复。不是离线 JSON 测试，也不是只加载模组。
- 任务、对话、NPC、区域共 10 份实际 JSON 通过 Draft 2020-12 Schema 校验；C# 编译及模组打包通过。

## 尚未实测或限制

- 引擎探针在隔离 dedicated server 加载的真实世界内以 single-player netMode 执行生产服务和真实对象，不模拟网络 socket；两个玩家对象独立不等于两个真实客户端。没有声称双客户端独立进度、重连时序或网络背包竞争通过。
- 图形客户端窗口在自动化选取时消失，未完成实际鼠标接取/交付/领奖；因此产品要求的“人工可见客户端操作验收”仍待执行，核心变体仅有引擎自动集成证据。
- 已验证错误 NPC/距离/scope 和菜单修订号重放；未完成全部恶意包/高并发 fuzz、配置哈希不一致客户端踢出实测。
- 水晶解锁/传送、抽卡、地图保护完整回归和旧真实玩家文件重进尚待人工测试；代码中非任务包 0～5 格式未变，但不能把未改动当作回归通过。
- 击杀目标有生产 GlobalNPC.OnKill 实现，状态机有事件计数测试；实际战斗击杀和参与判定未通过玩家操作实测。
- 本地角色首次入服导入和原版库存信任仍存在，不能宣称防改档/回档刷奖；共享任务奖励策略未决，不在本轮实现。

人工检查建议：在隔离副本中带 10 凝胶找出生点东侧旅人；分批交付/重进/领奖；走出再进入东侧区域找补给员领取拜访任务；装备木套手持木剑，再与旅人完成闲聊，找补给员领奖；A/B 同时交互并测试断线重进，最后回归水晶/抽卡/地图保护。未验收前不将 PR 标记 ready，不合并或关闭 Issue。
