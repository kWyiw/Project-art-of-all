# Unity 技术方案与开发计划

> 本文档定位：**技术决策 + 落地计划**，可直接作为立项文档 / 外包沟通依据 / 个人开发排期表。
> 版本：v1.0

---

## 0. 结论先行（TL;DR）

这个项目的难度**不在大富翁，也不在美术，而在"确定性"**。

它同时具备三种互相冲突的特性：

| 特性 | 带来的技术要求 |
|---|---|
| 回合制、可暂停 | 逻辑必须能随时序列化/恢复（断线重连、存档） |
| 实时 CD 自动战斗 | 战斗必须是**固定步长、无浮点、可复现**的确定性模拟 |
| 4 人联机 + CPU 托管 | 必须有一份**服务端权威**的规则实现，且和客户端是同一份代码 |

所以整套方案的骨架只有一句话：

> **把游戏规则写成一份纯 C#（不引用任何 UnityEngine）的确定性内核，让"服务器 / 客户端 / CPU AI / 平衡测试工具"都跑这一份内核；Unity 只负责把内核吐出的"事件流"演出来。**

如果这句话做到了，后面所有模块都是线性工作量；如果没做到（把规则写在 MonoBehaviour 里），到联机阶段基本等于重写。

**推荐路径**：Unity 6 LTS + 纯 C# 内核 + FishNet（主机权威）+ uGUI + ScriptableObject 数据驱动。
**团队 3 人（1 程序 / 1 美术 / 1 策划兼程序）约 10 个月到 EA；单人全栈约 14～18 个月。**

> **项目形态（v1.7 定调，优先级据此排）**：这是**4 人派对游戏**。
> 阶段 A 先做**单机**：1 真人 + 3 CPU。阶段 B 再做**联机**：4 真人。
> **两种模式规则完全一致**——同一份内核、同一套命令接口、同一张地图、同一个卡池、同样的随机分布。差别只有两点：那 3 个席位由谁填，以及命令要不要过网络。
> 由此推出的三条优先级：①**M5（CPU AI）不是可选项，是阶段 A 的必需品**，可玩 Demo 的关键路径是 `M1 → M2 → M4 → M5`；②M6（联机）整块后置，且**后做不会变贵**——单机已经在跑主机权威内核，M6 只加传输层；③任何"为了单机方便而分叉规则"的念头都要立刻掐掉，那是这个架构唯一会翻车的地方。

---

## 1. 设计输入

本方案的上游是五份文档，**数值与手感一律以它们为唯一权威**：

- `大富翁层规则书.md`：棋盘层流程、经济、升级、胜负、回合结构
- `战斗规则书.md`：一场战斗内部的全部裁决
- `卡牌构筑规则书.md`：卡牌、卡槽、获得与失去、构筑合法性
- `棋盘层双栏卡槽UI与拖拽交互规格.md`：卡槽与拖拽的交互规格
- `战斗与卡牌系统规格书.md`：Schema、事件总线、验收步骤

本文只谈**架构与排期**。任何数值（商店价格、战利品、升级曲线、卡槽宽度）都不在这份文档里再写一遍——写两遍就会变成两份互相打架的数字，那正是这类文档失效的最快方式。编码时直接引用规则编号（`R-*` / `BT-*` / `CJ-*` / `UI-*`）。

---

## 2. 技术选型

| 层 | 选型 | 理由 / 备选 |
|---|---|---|
| 引擎 | **Unity 6 LTS（6000.x）**，2D 模板 + URP 2D | 全新项目首选；若团队吃老教程，退 **2022.3 LTS**（资源兼容最好）。两者 API 差异对 2D 项目很小 |
| 逻辑内核 | 纯 C#（.NET Standard 2.1），**零 UnityEngine 引用** | 核心决策，见 §3 |
| UI | **uGUI + TextMeshPro**（局内 HUD、卡牌拖拽）+ **UI Toolkit**（主菜单/设置/房间） | 卡牌拖拽、复杂布局、粒子叠加，uGUI 生态成熟；纯列表式界面用 UI Toolkit 更快。不要全押 UI Toolkit，卡牌拖拽的迭代成本高 |
| 网络 | **FishNet**（开源、MIT） | 备选 Mirror（教程多、性能略弱）、NGO（官方但功能与文档滞后）。FishNet 支持 host/client 与 dedicated server 同构，正好匹配"主机权威"策略 |
| 传输 | Tugboat（UDP）/ 后期可换 Steamworks Datagram | 4 人小包，UDP 足够 |
| 序列化 | **MemoryPack**（源生成、快、无 GC） | 备选 MessagePack-CSharp、protobuf-net。战斗事件流每秒几十条，MemoryPack 的零分配很重要 |
| 确定随机 | **PCG32 / XorShift128+**（自实现，~40 行） | 不用 `UnityEngine.Random`，不用 `System.Random`（跨运行时版本不保证） |
| 数学 | **整型 + Q16.16 定点**（仅在必须小数时） | 骰子、碎片、CD 全是整数，能不用定点就不用 |
| 数据配置 | ScriptableObject（内容） + CSV/GoogleSheet 导出（数值） | 数值走表，策划能改；内容走 SO，程序能改 |
| 存档 | 客户端：JSON/PlayerPrefs；对局：服务端快照 | 对局存档 = 内核状态快照，见 §8 |
| 资源 | Addressables | 地图、角色、卡面按需加载 |
| 动画 | DOTween + 自己写的 `AnimationQueue` | 表现层通过队列串行播放，见 §3.3 |
| 音频 | Unity Audio Mixer（够用）；后期上 FMOD | |
| 本地化 | Unity Localization（第一天就接） | 中英双语，后期加语言零成本 |
| 测试 | NUnit（Unity Test Framework）+ 独立 `dotnet test`（跑纯 C# 内核） | 内核测试不启动 Unity，秒级反馈 |
| CI | GitHub Actions + GameCI + `dotnet test` | 每次提交跑内核单测 + 确定性回归 |
| 版本 | Git + Git LFS（美术资源） | Unity 项目必须配 `.gitattributes` 锁资产合并 |

### 2.1 随机数：一颗根种子 + 四条独立子流（已实现）

一局游戏里需要随机的地方不止骰子，还有商店货、奖励选项和战斗内的每一颗骰子。之前这些全从同一条 `Pcg32` 流里取，而且 `BoardGameplayController` 的 `matchSeed` 是个固定常量 `20261031` —— 结果就是**每局完全一样**：同样的骰子序列、同样的三件商店货、同样的奖励三选一。现在改成：

- **根种子每局现取**：`Assets/Game/Core/Match/MatchSeed.cs` 的 `MatchSeed.Create()` 把 `Guid.NewGuid()`、`DateTime.UtcNow.Ticks`、`System.Environment.TickCount`（注意不能只写 `Environment`，Unity 里有 `ProjectArtOfAll.Environment` 命名空间会抢解析）和一个 `Interlocked` 计数器一起过 SplitMix64 收尾，保证非 0 且不重复；取不到熵时回退 `0x2545F4914F6CDD1D`。
- **子流派生**：`MatchSeed.Derive(root, streamId)` = `Mix(root + GoldenGamma * (streamId + 1))`。
- **六条互不干扰的流**（`MatchController`）：`DiceStream = 0x4D41544348`（掷骰、传送落点）、`ShopStream`、`RewardStream`、`CombatStream`（`NextCombatSeed()`）、`EventStream`、`MonsterStream`（怪物模板抽取）。PCG32 用不同的 `sequence` 参数即得到独立流，所以「这次商店多刷一次」不会再挪动下一次掷骰或怪物模板的结果。
- **状态哈希包含六条流**：`MatchController.ComputeStateHash()` 把所有 `Pcg32.State` 一起折进 `StableHash`，回放/联机校验能发现随机流走偏。
- **可复现开关**：`BoardGameplayController` 的 `useFixedSeed` + `matchSeed`（默认关闭、默认 0）；打开后用固定种子，暂停菜单底部会显示「本局种子 XXXX（固定）」，否则显示「重开本局会换种子」。日志 `[Board] match seed 0123456789ABCDEF (random)`。
- **CPU 也有自己的种子**：`CpuBrain` 用 `MatchSeed.Derive(activeSeed, 0x43505500 + 玩家号)`，不再与对局随机纠缠。
- **怪物按阶段随机抽模板**：`MatchState.MonsterPhase` 按全场等级判定早期 / 中期 / 晚期，`MonsterRoster` 保存模板名、生命、战斗栏与容量等级，`ResolveMonster` 从独立的 `MonsterStream` 等概率抽取。怪物生命直接覆盖战斗快照的默认等级生命；名字也进入战斗快照，回放和结算页显示实际抽中的怪物。
- **开局不发牌**：`MatchController.CreateStarterDeck()` 返回空表、`CreatePlayers` 给每人 `StartingShards = 10`；原来的固定起始套只留在 `MonsterDecks` 作旧模拟兼容，棋盘怪物已改用阶段化 `MonsterRoster`。回归测试要验栏位、相邻、战斗数值时，用 `SeedLoadout(player, uid, ids...)` 往背包里塞牌，不再依赖开局手牌。
- **回归**：`Tests/Game.Core.Checks` 的 `CheckRandomness()` / `CheckMonsterPhases()` 断言 512 个根种子互不相同、子流派生确定、同种子复现骰子与怪物抽取、阶段边界正确、每套怪物牌都能解析且装得下，并用真实怪物遭遇验证模板生命进入战斗快照；日常 `Tools/MatchSim --brains` 跑 100 局，发布前平衡审计再扩到 500 局。

### 关于"用不用 Steamworks / 联机后端"

- **第一版：Steam 好友局即可**。用 Steam Lobby 做房间列表 + Steam P2P（FishNet 的 Steam transport 或 Facepunch.Steamworks）。零服务器成本，4 人回合制对延迟极宽容。
- **Dedicated Server（Linux headless）不是第一阶段目标**，但架构要留好：内核是纯 C#，把 `Game.Core` 挂到一个 `dotnet` 控制台程序里就是一个服务器，工作量约 1 周。等有排位/反作弊需求再上。
- **账号/战绩/云存档**：不要自研。用 Steam 成就 + 一个极简 REST（或 Supabase / Nakama）即可。

---

## 3. 分层架构（这是整份方案的核心）

```
┌──────────────────────────────────────────────────────────────┐
│  Client (Unity)                                              │
│  ┌────────────┐  ┌──────────────┐  ┌──────────┐  ┌────────┐  │
│  │ Networking │→ │ Presentation │  │   UI     │  │ Input  │  │
│  │  (FishNet) │  │ (动画/特效)  │  │ (uGUI)   │  │        │  │
│  └─────┬──────┘  └──────▲───────┘  └──────────┘  └────────┘  │
└────────┼─────────────────┼───────────────────────────────────┘
         │ Command(输入)    │ GameEvent[] (唯一输出通道)
┌────────▼─────────────────┴───────────────────────────────────┐
│  Game.Core  ← 纯 C#，确定性，无 Unity API                     │
│  ┌──────────┬──────────┬──────────┬──────────┬─────────────┐  │
│  │ Board/   │ Cards/   │ Combat   │ Economy/ │  Match      │  │
│  │ Movement │ Effects  │ (fixed   │ Leveling │  StateMachine│ │
│  │ (Graph)  │ (SO+DSL) │  tick)   │          │             │  │
│  ├──────────┴──────────┴──────────┴──────────┴─────────────┤  │
│  │ DeterministicRng · Clock · EventLog · StateSnapshot      │  │
│  └──────────────────────────────────────────────────────────┘  │
└───────┬──────────────────────────────┬───────────────────────┘
        │ 同一份 DLL/源码               │
┌───────▼────────┐            ┌────────▼─────────┐
│ CPU AI Agent   │            │ Dedicated Server │
│ (行为树/效用)  │            │ (headless Linux) │
└────────────────┘            └──────────────────┘

         ┌──────────────────────────────┐
         │ tools/BalanceSim (命令行)    │  ← 复用 Core，跑 10 万局不出图
         └──────────────────────────────┘
```

### 3.1 为什么"内核必须纯 C#"

四个刚性理由，任何一个都足以成立：

1. **CPU AI 要复用规则**。AI 必须能"虚拟走一步看看结果"，这要求规则可以被实例化、克隆、快速试算。写在 MonoBehaviour 里做不到。
2. **战斗回放要确定**。客户端不模拟战斗，只回放服务器的事件流；若规则在两处分别实现，永远对不齐。
3. **平衡测试要离线跑**。`dotnet run --project tools/BalanceSim -- 100000` 一晚跑十万局，输出胜率/平均时长/经济曲线。这是小型团队做数值平衡唯一的现实手段。
4. **测试要秒级**。纯 C# 单测不需要起 Unity（省 30 秒/次 × 一天 100 次）。

**落地方式（关键工程细节）**：源码放在 `Assets/Game/Core/`（这样 Unity 直接编译），同时在仓库根建一个 `Game.Core.csproj`，用 `<Compile Include="Assets/Game/Core/**/*.cs" />` 把同一批文件纳入 dotnet 编译。**一份源码，两个编译器**，避免出现"Unity 里能跑、服务器编不过"。

### 3.2 三条必须写进代码规范的铁律

| 铁律 | 违反后果 | 检查手段 |
|---|---|---|
| Core 里禁止 `using UnityEngine` | 服务器编不过 / 单测起不来 | Roslyn 分析器或 asmdef 引用隔离 + CI grep |
| Core 里禁止 `float` / `double`（用于玩法数值） | 联机不同步、回放不一致 | 同上；CD 用 int tick，概率用整数百分比 |
| Core 里禁止 `Dictionary` 遍历顺序影响结果 | 结果随机漂移 | Code Review + 确定性哈希测试 |

### 3.3 "事件流"是逻辑与表现之间唯一的桥

所有玩法逻辑的产出只有一个：`List<GameEvent>`。表现层按顺序消费、播动画、播音效。

```csharp
// Core 产出（示意）
public abstract record GameEvent { public int Tick; public int Seq; }

public sealed record DiceRolled(int PlayerId, int Value, int Tick) : GameEvent;
public sealed record PlayerMoved(int PlayerId, int FromNode, int ToNode, int StepIndex) : GameEvent;
public sealed record CardBought(int PlayerId, int CardUid, int ShardCost) : GameEvent;
public sealed record CombatStarted(int AttackerId, int DefenderId) : GameEvent;
public sealed record CardCast(int PlayerId, int SlotIndex, int CardUid) : GameEvent;
public sealed record DamageDealt(int TargetId, int Amount, int ShieldAbsorbed) : GameEvent;
public sealed record CombatEnded(int WinnerId, CombatResult Result) : GameEvent;
public sealed record LeveledUp(int PlayerId, int NewLevel) : GameEvent;
```

客户端消费：

```csharp
// 表现层：严格串行，动画结束才放下一个事件
foreach (var e in events)
{
    var anim = _presenter.Create(e);        // 每个事件映射一个 Tween/Awaitable
    await anim.PlayAsync(destroyCancellationToken);
}
```

**收益**：

- 战斗只需要服务器把事件流发过来，客户端 `await` 着播，**零预测、零回滚、永不同步**（因为战斗期间玩家没有任何输入，这是本项目最大的幸运）。
- 单机模式下同一套代码 → 联机 = 把事件流的来源从"本地内核"换成"网络"。
- 想看回放/做 Bug 复现，只要存下 `seed + 命令流`，重放即可。

### 3.4 权威归属：主机权威（Host Authority），不是 P2P 锁步

| 方案 | 结论 |
|---|---|
| 锁步（RTS 式） | ❌ 需要严格同版本 + 全程模拟，断线重连极难 |
| 全客户端各自模拟 | ❌ 作弊、不同步 |
| **主机权威（一个玩家客户端跑完整 Core）** | ✅ 推荐。4 人好友局，作弊动机低；断线重连只要快照 + 事件补偿 |
| 专用服务器权威 | ✅ 后期做排位时切换，代码路径完全一致（Core 不变，只换宿主） |

主机权威的具体做法：`MatchHost` 是一个普通 C# 类，持有 `GameState` + `IRemoteTransport`。它既可以是 `NetManager.IsServer`，也可以是单机模式下的 `LocalTransport`（直接同步调用）。**单机和联机走同一条代码路径**，不要写两套。

---

## 4. 领域模型（Core 的数据结构）

```csharp
// ── 地图：有向图，不是二维格子 ──────────────────────────
public enum TileType { Start, Home, Reward, Monster, Shop, Teleport, Event, Empty }

public sealed class MapNode
{
    public int Id;
    public TileType Type;
    public int OwnerPlayerId;   // 仅 Home 有效，-1 表示无
    public Vector2Int LayoutPos; // 纯表现用（美术摆位），不参与逻辑
    public List<int> OutEdges;   // 出边（岔路口 = Count > 1）
    public int InEdgeFrom;       // 通常是单入边，传送/汇合点可能多入
}

public sealed class MapGraph
{
    public MapNode[] Nodes;
    public int[] TeleportGroup;              // 同类下标可互传
    public int StepsBetween(int a, int b);   // 用于 AI 估价：最短路
}

// ── 玩家（注意：这里没有 HP。棋盘层不存在生命值，见 战斗规则书 BT-4.7）────
public sealed class PlayerState
{
    public int Id;                 // 0..3
    public string Name;
    public int Level;              // 1..6（战斗内生命上限由 Level 查表得到）
    public int Shard;
    public int WinCount;           // 胜场数（升级另一条轨道）
    public UpgradePath Path;       // Shard 或 WinCount
    public int CurrentNode;
    public int HomeNode;

    public CardInstance[] Backpack = new CardInstance[10];   // 背包 10 格
    public CardInstance[] BattleSlots;                        // 长度随等级 4/6/8/10
    public List<Trap> Traps;      // 自己布下的陷阱
    public int PvpImmuneUntilTurn;
    // ⚠ 不要在这里加 _hp / _shield。护盾只活在战斗内（BT-4.5），
    //    这里一旦有血量字段，"残血补给""复活药"这类系统就会偷偷长回来。
}

// ── 卡牌 ────────────────────────────────────────────────
public sealed class CardDefinition      // 来自 ScriptableObject
{
    public string Id;
    public int SlotCost;                // 1c / 2c
    public int CooldownTicks;           // 0 = 无 CD（理财卡）
    public CardCategory Category;       // 攻击/技能/能力/理财/消耗品/陷阱
    public CardScope Scope;             // Combat / Passive / Sell / OnStop ...
    public int BaseSellPrice;
    public List<EffectData> Effects;    // 组成式效果
    public string TextZh, TextEn;
    public string ArtKey;
}

public sealed class CardInstance
{
    public int Uid;                     // 全局唯一，用于事件引用
    public string DefId;
    public int SlotIndex;               // 在哪个栏位的第几格
    public bool IsBattleSlot;
    public List<CardModifier> RuntimeModifiers; // "好运"这类动态修正
}
```

### 4.1 关于 `1c / 2c` 的格位系统

卡牌占 1～2 格，背包 10 格、战斗栏 4～10 格。两种实现：

| 方案 | 优点 | 缺点 | 结论 |
|---|---|---|---|
| A. 固定槽位数组（每格放一张 1c；2c 卡占 `SlotIndex` 与 `SlotIndex+1` 两个） | 简单，拖拽直观，相邻关系好算 | 2c 卡只能从偶数格起放（需要偏移规则） | ✅ 推荐（MVP） |
| B. 真实二维网格（6×4 拼图） | 空间玩法深度高 | 拖拽、旋转、寻路、UI 工作量 ×3 | 后期可升级 |

**用 A 起步**，把 `SlotCost` 保留在数据里，将来换 B 只改布局层。

### 4.2 相邻修正（"好运：右侧相邻攻击牌 +2 点数"）的实现

这是卡牌系统里最容易写成一团乱麻的地方。正确的做法是**两阶段结算**：

```
阶段 1（静态重算 static recompute，在布局变化/战斗开始时执行一次）：
    for each card in battleSlots:
        modifiers[card] = 所有 aura 来源的修正之和
    → 结果缓存进 CardInstance.RuntimeModifiers，带 dirty 标记

阶段 2（运行时，卡牌触发时）：
    finalValue = DieRoll(base) + sum(modifiers)   // 先投骰，再加修正
    → 严格按 (tick, slotIndex, uid) 排序避免顺序不确定
```

要点：

- **投骰与修正的先后必须写进卡牌文本规则**（"造成 1D6 伤害"配"好运 +2"，是 1D6+2 还是 (1+2)D6？文档没写，建议 **先骰后加**，并在卡面写清）。
- `aura` 卡（好运）自身**不消耗 CD**，是常驻被动；把它标成 `Scope = BattleSlotPassive`。
- 布局一变就 `dirty = true`，在下一个 tick 边界统一重算，**不要在事件回调里就地改数值**。

---

## 5. 卡牌效果系统：三种方案怎么选

这是项目的**第二个关键决策**（第一个是纯 C# 内核）。做错了，每加 10 张卡就要改一次核心代码，卡片系统很快会失去扩展性。

| 方案 | 加一张新卡的成本 | 上限 | 适用 |
|---|---|---|---|
| ① 每种卡一个 C# 类 | 改代码 + 重新编译 | 30～50 张后失控 | ❌ |
| ② **ScriptableObject 组成式**（原子效果 + 参数） | 拖拽配置，0 行代码 | 100～150 张 | ✅ **推荐** |
| ③ 脚本 DSL（Lua/自定义表达式） | 写一行脚本 | 上限极高，但需自建运行时/沙箱/调试器，投入 3～4 周 | 后期再说 |

**推荐的 ② 的具体形态**：

```csharp
// 原子效果（枚举 + 参数），ScriptableObject 里拖拽组合
public enum EffectOp {
    DealDamage, GainShield, ApplyPoison, ApplyBurn, Heal, GainShard,
    GainDiceModifier, RepeatNext, TeleportToHome, PlaceTrap, StealShard, DrawTempCard
}

public sealed class EffectData
{
    public EffectOp Op;
    public DiceExpr Amount;     // 1D6+2 / 固定值 / 对手碎片的 20%
    public EffectTarget Target; // Self / Enemy / AdjacentCard
    public int Chance;          // 0..100 整数百分比
}

// 六个示例卡在数据里的样子（无需一行新代码）：
// 打击   : 1c, CD180, [DealDamage 1D6]                    Target=Enemy
// 防御   : 1c, CD180, [GainShield 1D6]                    Target=Self
// 剧毒   : 2c, CD180, [ApplyPoison 1D4]                   Target=Enemy
// 好运   : 1c, CD0,   [GainDiceModifier +2]               Target=AdjacentRight(AttackOnly)
// 草场   : 2c, CD0,   [GainShard 1]  触发时机=OnActionEnd  Scope=Passive, 背包也生效
// 车票   : 1c, CD0,   [TeleportToHome] 触发时机=OnSell     Scope=Sell
// 敲诈   : 1c, CD0,   [PlaceTrap gold=5] 触发时机=OnSell   Scope=Sell
```

**触发时机（Trigger）枚举是这套系统的关键**，先把文档里所有"出售时/行动后/停在/战斗开始时/受击时"列出来：

```
OnBattleStart / OnBattleEnd / OnCast(CD到期) / OnHit / OnHurt /
OnSell / OnBuy / OnStopAtTile / OnPassTile / OnActionEnd / OnTurnStart /
OnLevelUp / OnPvpWin / OnPvpLose / OnTrapTriggered
```

**扩展性兜底**：留一个 `IEffectHandler` 接口，只有确实无法用原子效果表达的卡（比如"复制对手血量最低的卡"）才写 C# 类。比例控制在 10% 以内。

**编辑器收益**：写一个卡牌编辑器窗口（列表 + 搜索 + 数值校验 + 一键生成 `CardDefinition` 资产 + 自动导出对照表），投入约 3 天，之后每张卡 3 分钟配完。这是投入产出比最高的工具。

---

## 6. 回合流程：权威状态机

文档第三节的流程是**线性描述**，但"行走中遇到岔路/玩家/home 要暂停等待选择"意味着**移动是可中断、可恢复的异步过程**。必须用显式状态机表达，否则联机 + 断线会崩。

```
Idle
 └→ TurnStart          （全局发碎片：每 3 轮全员 +5，见 `大富翁层规则书.md` §2.6）
     └→ FreeAction     （自由操作：买卡/卖卡/调布局）   ← 有回合计时 90s，超时自动跳过
         └→ Rolling    （掷骰，RNG 从 (seed, turn, playerId) 派生）
             └→ Moving ←────────────────────┐
                 ├─ 到达岔路口 → AwaitChoice(Fork)   ──┐
                 ├─ 路过其他玩家 → AwaitChoice(PvP)  ──┤→ 玩家选择后回 Moving
                 ├─ 路过自己 home → AwaitChoice(Stop) ─┘
                 ├─ 步数耗尽 → TileResolve
                 └─ 传送到其他传送格 → 从新节点继续计步
                     └→ TileResolve  （按地块类型分发：奖励/怪物/商店/事件）
                         ├─ 商店 → ShopUI（同一 FreeAction 规则）
                         ├─ 怪物/玩家 → Combat
                         └─ 到达 home 且满足升级条件 → LevelUp
                             └→ TurnEnd（OnActionEnd 结算：草场等理财卡发钱）
                                 └→ 下一玩家 / 全局计时 → TurnStart
```

**必须实现的三个"防卡死"机制**（联机游戏 80% 的差评来自这里）：

1. **每个 AwaitChoice 有超时**（默认 25 秒），超时取默认项（岔路走第一条边 / PvP 选择继续走 / home 选择不停）。
2. **断线玩家自动托管**：AI 接管，重连后归还。（直接复用 §9 的 CPU AI，一份代码两种用途）
3. **完整的 `TurnLog`**：记录每个状态迁移，出 Bug 时能一键导出对局 JSON 复现。

> 实现建议：状态机不要用第三方库，就用一个 `MatchPhase` 枚举 + `MatchController.Tick()` 的 switch，每个阶段自己决定何时迁移。150 行以内，比任何框架都好调试。

---

## 7. 战斗模块（确定性实时模拟）

这是全场唯一"实时"的部分，也最容易出错。

### 7.1 规则

- **固定步长 60 tick/s**，逻辑里只有 `int tick`，没有任何 `Time.deltaTime`。
- 每个战斗卡牌槽位维护 `ReadyAtTick`。`tick == ReadyAtTick` 时释放，释放后 `ReadyAtTick += CooldownTicks`。
- 释放顺序：同一 tick 内按 `slotIndex` 升序，再按 `uid` 升序（消除不确定性）。
- 目标选择：默认"对方"（单位对单位）；若将来做多单位，按 `最低血量 → slotIndex` 确定。
- 超时惩罚：1200 tick（20 秒）起，每 6 tick 双方各受 `(k+9)/10` 伤害（走普通 absorb 路径，会被护盾吸收）；3600 tick（60 秒）强制平局。
- 胜负：任一方 HP ≤ 0 → 结束；同 tick 双方都 ≤ 0 → 平局。

### 7.2 架构

```csharp
public sealed class CombatSim
{
    private CombatState _state;
    private readonly List<GameEvent> _events = new();

    public bool IsFinished { get; private set; }

    /// 由外部按 60Hz 驱动；单机模式跟 Time，联机模式由主机驱动后发事件
    public void Tick()
    {
        _state.Tick++;
        ProcessTimedEffects();     // 中毒/灼烧/再生/超时惩罚（惩罚走普通 absorb，会被护盾吸收）
        ResolveReadyCards();       // 扫描 ReadyAtTick == Tick
        CheckVictory();
    }

    public CombatState Clone();                    // 给 AI 试算用（关键！）
    public ulong ComputeHash();                    // 确定性校验
}
```

**`Clone()` 是给 AI 用的**：AI 在"买这张卡还是那张卡"时，会克隆自己的状态跑一遍虚拟战斗看胜率。没有纯 C# 内核就做不了这个，AI 会非常蠢。

### 7.3 表现与逻辑的同步

战斗期间玩家 **0 输入**（这是本设计最幸运的地方），所以：

```
主机：跑 CombatSim（60Hz）→ 攒事件 → 每 100ms 打包发一批（带 tick 戳）
客户端：收包 → 入队 → AnimationQueue 串行播放 → 与逻辑进度差保持在 300ms 内
```

**不需要预测、不需要回滚、不需要状态同步**，只需要事件流。这是我把"确定性内核"列为第一优先级的最大回报。

### 7.4 战斗的"可观看性"

自动战斗如果只是两根血条在掉，会很无聊。建议表现层加：

- 卡牌图标从槽位飞向目标（0.15s）+ 命中顿帧（0.05s）+ 屏幕轻微震动。
- 伤害数字按"1D6=4(+2)"的形式显示骰子过程，让玩家看懂"我的构筑为什么弱"。
- 战斗结束时给出贡献统计（哪张卡打了多少伤害）——这是构筑类游戏留存的关键反馈。

> 贡献统计顺便就是**平衡工具**：它能直接告诉你"打击"占了 40% 的输出，该削了。

---

## 8. 存档 / 断线重连 / 回放（一套东西）

三者本质相同：**恢复一个 `GameState`，然后重放一段事件**。

```
存档文件 = {
  version, seed,
  stateSnapshot: 完整 GameState 的 MemoryPack 二进制（通常 < 20KB）,
  commandLog: [ {turn, playerId, command} ... ]   // 可选，用于回放/校验
}
```

- **本地存档**：每个玩家回合结束自动存一次（写临时文件再原子重命名，防断电毁档）。
- **断线重连**：主机把快照 + 最近 200 条事件发给重连者，客户端先 `Load(snapshot)`（不播动画），再从"当前状态"继续播。
- **回放**：`seed + commandLog` 重跑内核，配一个"回放播放器"（复用 AnimationQueue）。开发期配合确定性哈希，能定位 99% 的规则 Bug。
- **版本兼容**：快照里写 `rulesVersion`，跨版本直接判"存档不兼容"比"试图迁移"安全得多。

---

## 9. CPU AI

分三层，逐层加成本：

| 层 | 做法 | 投入 | 效果 |
|---|---|---|---|
| L1 规则驱动（MVP 必做） | 固定策略：有钱就买、血少就卖、看到比自己弱的人就打 | 3 天 | 能陪玩，但蠢 |
| L2 效用评估 | 对每个可选动作算分：`Δ(血量预计) + Δ(碎片) + Δ(升级距离)`，用 `CombatSim.Clone()` 做 20 次未来战斗采样 | 1.5 周 | 明显的"感觉在思考" |
| L3 难度分档 | 用 L2 的评分加噪声/限制信息量造出"简单/普通/困难" | 3 天 | 新手体验 |

**实现要点**：

- AI 必须是 Core 的一个"客户端"，只能通过 `IMatchCommandSink` 发命令，**不能直接改 GameState**（否则必然写出作弊 AI）。这条在单机模式下同样成立——单机跑的就是主机权威内核，AI 与真人走同一条命令入口（`R-CPU-001`）。
- **信息集必须与真人相等**（`R-CPU-002`）：AI 只能读到公共状态 + 自己的卡槽，**不能读对手背包里的具体卡牌与效果数值**。日志里要能断言这一点，否则难度分档就是假的（"困难"只是"偷看"）。
- 加一个 `AiThinkingDelay`（0.8～1.5s 随机），否则 AI 秒回会让人怀疑自己在和脚本玩；但**决策本身必须在 300ms 内算完**（联机托管 100ms，`R-CPU-003`）。
- 三个 CPU 应该长得不一样：同一份内核 + 同样的信息集，只把评分权重随机化（激进/保守/理财/狩猎），人格存进对局数据。否则四人局会变成"三个同一个对手"。
- **反直觉但重要**：AI 是平衡测试的副产品。L2 做出来之后，`BalanceSim` 跑 10 万局就能出"哪条升级路线胜率高 20%"这种报告。

> **排期影响（v1.7）**：既然是"先做单机"，M5（CPU）从"可选优化"变成**阶段 A 的必需项**，可玩 Demo 的关键路径是 `M1 → M2 → M4 → M5`，M6（联机）整个后置。好消息是 M6 的成本不会因此上升——单机和联机跑的是同一份内核与同一条命令路径，M6 只增加传输层。

---

## 10. 联机模块

| 功能 | 方案 | 备注 |
|---|---|---|
| 房间 | Steam Lobby（好友局）/ IP 直连（调试） | 房间列表 + 邀请链接 |
| 人数 | **固定 4 人**（1 真人 + 3 CPU，或 4 真人） | v1 的平衡与 UI 只针对 4 人局；引擎里 `playerCount` 仍参数化，方便用 2 人局做快速调试，但不承诺 2 人平衡 |
| 权威 | 主机权威（§3.4） | 房主退出 → 转移到"等级最高/在线最早"的玩家 |
| 断线 | 60s 重连窗口 + AI 托管 | |
| 观战 | 后期；事件流天然支持 | |
| 延迟容忍 | 回合制，命令走可靠通道；战斗事件走可靠有序通道 | 不需要任何插值/预测网络代码 |

**联机的真正工作量不在同步，在"异常路径"**：房主拔线、玩家超时、同时触发、中途加入、版本不一致。建议列一张 30 条的"异常用例清单"，逐条写测试——这是联机质量的全部。

---

## 11. UI 实现方案

按文档第四节：

```
┌──────────────────────────────────────────────────────────────┐
│ [P1 头像 等级 碎片 升级方式]              [P4 头像 ...]      │  ← 四角玩家信息（独立 Canvas，不随地图缩放）
│                                                              │
│                    ┌────────────────────────┐                │
│                    │                        │                │
│      [P2]          │      地图视口           │      [P3]      │  ← 正交相机，聚焦自己，可拖动/缩放
│                    │   （节点图 + 角色）     │                │
│                    │                        │                │
│                    └────────────────────────┘                │
│  ┌────────────────────────────────────────────────────────┐  │
│  │ 战 斗 栏：[ ][ ][ ][ ]      4/6/8/10 格                 │  │  ← 下方两列车队
│  │ 背 包 栏：[ ][ ][ ][ ][ ][ ][ ][ ][ ][ ]  10 格          │  │
│  └────────────────────────────────────────────────────────┘  │
│  [掷骰子]  [回合 12/90s]                                     │
└──────────────────────────────────────────────────────────────┘
事件（战斗/商店/奖励）→ 覆盖"卡组以上"区域，半透明遮罩 + 悬浮窗
```

**关键技术点**：

1. **地图不随 HUD 缩放**：地图用独立 `Camera`（正交，`LayerMask` 隔离），HUD 用 `Screen Space - Overlay` Canvas。`Map1` / `Map2` 共用 `BoardCameraController`：默认平滑跟随当前行动棋子，滚轮按倍率缩放；缩小到最远时按当前地图的实际地块包围盒动态计算正交尺寸，并把焦点渐变到地图中心，保证整张地图进入画面。右键 / 中键拖动后进入临时手动视角，棋子再次移动或切换行动者时恢复跟随。
2. **卡牌拖拽**：`IBeginDragHandler/IDragHandler/IEndDragHandler` + 一个"卡牌幽灵层"（DragLayer，最高 Sort Order）。落点校验在 `IEndDragHandler` 里做，非法落点播回弹动画。
3. **布局缓存**：每次拖拽重算所有槽位的目标位置时用 `LayoutGroup` 会有性能抖动，建议**自己算目标位置 + DOTween 移动**，不用 LayoutGroup。
4. **大量卡牌实例**：池化 `CardView`（20 个足够），不要 Instantiate/Destroy。
5. **事件悬浮窗**：做成一个统一的 `EventPopupController`，内部用 `switch (eventType)` 加载不同 Prefab（商店/奖励/战斗/升级），避免 5 套弹窗代码。

**关于 uGUI vs UI Toolkit 的最终建议**：局内 HUD 全部 uGUI；主菜单、设置、房间列表、卡牌图鉴用 UI Toolkit（`UIDocument` + USS，写起来像网页）。两者可以共存在同一个场景。

---

## 12. 目录结构与 Assembly Definition

```
DiceBazaar/
├─ Assets/
│  ├─ Game/
│  │  ├─ Core/                    # asmdef: Game.Core  ← 禁止引用 UnityEngine
│  │  │  ├─ Board/                # MapGraph, MovementSolver
│  │  │  ├─ Cards/                # CardDefinition, EffectResolver, AuraCalculator
│  │  │  ├─ Combat/               # CombatSim, CombatState, StatusEffects
│  │  │  ├─ Economy/              # ShardLedger, ShopService
│  │  │  ├─ Progression/          # LevelTable, UpgradeService
│  │  │  ├─ Match/                # MatchController (状态机), TurnLog
│  │  │  ├─ Rng/                  # Pcg32, DiceExpr
│  │  │  ├─ Events/               # GameEvent 定义
│  │  │  └─ Snapshot/             # 序列化
│  │  ├─ Protocol/                # asmdef: Game.Protocol (网络消息 + MemoryPack)
│  │  ├─ Client/
│  │  │  ├─ Net/                  # asmdef: Game.Client.Net (FishNet)
│  │  │  ├─ Presentation/         # asmdef: Game.Client.Presentation (动画队列/表现)
│  │  │  ├─ UI/                   # asmdef: Game.Client.UI (uGUI)
│  │  │  └─ Flow/                 # asmdef: Game.Client.Flow (场景切换/主菜单)
│  │  └─ Ai/                      # asmdef: Game.Ai（Core 的消费者）
│  ├─ Content/                    # ScriptableObject 资产 + Addressables
│  │  ├─ Cards/  Maps/  Characters/  Balance/
│  ├─ Art/  Audio/  Prefabs/  Scenes/
│  └─ Tests/                      # asmdef: Game.Tests（引用 nunit）
├─ Server/                        # dotnet 控制台/ASP.NET（引用 Game.Core）
├─ tools/
│  ├─ BalanceSim/                 # dotnet run -- 100000
│  └─ CardEditor/                 # Unity Editor 窗口
├─ Game.Core.csproj               # <Compile Include="Assets/Game/Core/**/*.cs"/>
└─ docs/DesignDecisions.md
```

**为什么要折腾 asmdef**：Core 独立成程序集后，"有没有引用 UnityEngine"是**编译器级**的强制，而不是靠自觉。这是整个方案里最便宜、最有效的一条投资。

---

## 13. 里程碑计划（3 人团队 / 约 40 周）

> 每一阶段都以"**可运行的构建产物**"为验收，不接受"代码写完了但跑不起来"。

### M0 · 预研与骨架（2 周）
- 建仓、Unity 版本锁定、`.gitattributes`、asmdef 分离、CI（`dotnet test` + `Unity -batchmode -runTests`）。
- 通读五份规则书，把编码前仍待拍板的点写进 `DesignDecisions.md`（数值口径以规则书为准，不另立一份）。
- **验收**：Core 能在 `dotnet test` 里跑通一个"掷 1000 次 1D6，分布误差 < 1%"的测试。

### M1 · 行动内核原型（4 周）："能走了"
- MapGraph 数据结构 + 编辑器摆图工具（GraphView 或简单的手写编辑器窗口）。
- 骰子、移动、岔路暂停、传送、home 停留、经过其他玩家。
- 纯命令行/文字界面的对局（不用美术）。
- **验收**：4 个 AI 在自己的回合里走完 200 回合不卡死、不越界、状态哈希每次一致。

### M2 · 卡牌 + 战斗内核（6 周）："能打了"
- CardDefinition / EffectOp / 效果解析器 / aura 重算。
- CombatSim 60Hz、CD、中毒、护盾、20 秒超时惩罚 / 60 秒平局。
- 6 张示例卡（打击/防御/剧毒/好运/草场/车票/敲诈）全部数据化配置。
- **验收**：两个 AI 卡组对战 10 万局，平均时长 12～20s，胜负比 45%～55%（说明数值没有一边倒）；同一 seed 两次跑出的事件流字节级一致。

### M3 · 经济 + 升级 + 胜负闭环（4 周）："能赢能输"
- 商店、碎片经济、全局发碎片、PVP 抢夺、双轨升级、6 级胜利判定。
- **验收**：一整局 4 AI 对战能跑到有胜者，输出统计报表（平均局时长、碎片曲线、升级路径胜率）。

### M4 · 表现层与 UI（6 周）："像个游戏了"
- AnimationQueue + 全部 GameEvent 的表现映射。
- 地图渲染（节点 + 路径 + 角色棋子 + 相机跟随）。
- HUD：四角玩家栏、掷骰、事件悬浮窗。
- **场地信息卡 + 地块悬停说明 + 回合横幅**（`Assets/Scripts/Board/BoardFieldInfoPanel.cs` 一个文件里三个视图，全部是运行时搭的 uGUI）：
  - `BoardFieldInfoPanel`：棋盘左上角常驻，显示地图名、`第 N 轮 · 第 M 手`、`每 3 轮：全员各得 5 碎片`、结算口径提示，以及**你自己的 Norma 进度**（`碎片 x/阈值 或 胜场 y/阈值`，阈值走内核 `NormaRules.GetThreshold`）。
  - `BoardTileTooltip`：把鼠标射线打到棋盘平面、取最近的地块，显示地块类型 / 归属 / 效果说明（奖励、商店、怪物、首领、传送、家各不相同），不用碰撞体，所以场景板与运行时生成的板都能用。
  - `BoardRoundBanner`：新的一轮开始时在棋盘中央闪一条「第 N 轮」横幅，淡入淡出后自毁，不拦射线。
- **路过其他玩家：开战 / 无视二选一**（`BoardHudController.ShowPlayerEncounter(..., Action onIgnored)` + `BoardGameplayController.PlanAndSubmitMove`）：走到别人所在格子时，如果这一格不是这一轮的终点（`step + 1 < steps`，即只是**经过**），遭遇战面板多出一个灰色「无视，继续走」按钮；选「开战」等价于主动停下（`targetNodeId = current`，剩余步数作废），选「无视」就 `continue` 继续走，并且**不传 `TargetNodeId`**——内核只在带 `TargetNodeId` 的 `MoveCommand` 上调用 `ResolvePlayerEncounter`，所以走完整轮不会触发战斗。正好落在别人格子上（终点）时面板改成「应战 / 避开」：`ShowPlayerEncounter(..., onIgnored, ignoreLabel: "避开", subtitle: ...)` 与路过共用一块面板；选「避开」时 `BoardGameplayController` 把 `MoveCommand.AvoidEncounter` 置真，内核 `HandleMove` 跳过 `ResolvePlayerEncounter`，玩家停在该格、下一轮从这里出发，两人同格（`R-TILE-009`）。CPU 座位不开这两个出口（`automaticTurn` 分支直接走老的强制流程）。同格多人时，内核把其他玩家按编号升序放入 PvP 队列并逐个触发 `ResolvePendingCombatCommand`；1P 对 2P/3P/4P 的顺序为 1-2 → 1-3 → 1-4，全部 PvP 后才进入地块效果/怪物战。内核断言在 `CheckPassThroughOpponent` 与 `CheckSequentialMultiPvpCombatQueue`。
- **路过自家 Home 的停步二选一**（`BoardHomeStopView` + `BoardGameplayController.PlanAndSubmitMove`）：骰子还没走完却经过自家 Home 时（`step + 1 < steps && current == movingPlayer.HomeNode`，且不是 CPU 自动回合），`BoardHudController.ShowHomeStopPrompt(Action<bool>)` 弹出全屏遮罩 + 「停在家 / 继续前进」；选「停在家」就把 `targetNodeId` 改成当前格并 `break`，内核用 `MoveCommand(playerId, targetNodeId)` 重放一条更短的路径（`MovementSolver.Walk` 本来就对任意步数可达的自家 Home 产出候选，不需要新命令），剩余点数作废；选「继续前进」则照常往下走。内核断言在 `CheckEarlyHomeStop`（四个家首尾相接的环形图上找一次「路过自家 Home 且步数小于骰值」的掷骰，断言走动步数等于提前停的步数、终点是自家 Home、回合直接结束）。
- **岔路方向高亮**（`Assets/Scripts/Board/BoardForkHighlight.cs`）：玩家走到需要选方向的岔路时，`BoardGameplayController.CreateForkChoices` 为每个可选项分配一种方向色（`ForkChoiceColors` 前四项：琥珀 / 青 / 薄荷 / 淡紫），同一个颜色既用于屏幕上的箭头按钮底色（`BoardHudController.ShowForkChoices`，字形改深色保证可读），也用于 `BoardForkHighlight` 盖在目标地块顶面的脉动薄片，所以"点哪个按钮会去哪块地"一眼可见；选完（或 CPU 自动走）立刻 `Clear()`。薄片是无碰撞体的半透明方块，按父级 `lossyScale` 反算 `localScale`，对旋转/自适应缩放后的生成地图同样准确。**高亮的是这一轮走完预计停留的地块**：`CreateForkChoices` 用 `MovementSolver.PredictLanding(graph, 当前格, 来路, 剩余步数, 该方向的第一格)` 把后面的步数一起走完（后面的岔路按直行优先预测，因为提前没法再问一次），箭头按钮也摆在预测落点上方，箭头符号仍表示**下一步**的方向。
- **力直格（只能直行的三向格）**：`BoardMapCell.ForceStraight` → `MapNode.ForceStraight`，`MapGraph.LegalNextNodes` 在 `ForceStraight && straight.Count > 0` 时只返回直行边。`BoardMapLibrary` 用 `StraightOnlyCells` 列出甜点回廊的四块怪物地 (2,4)/(3,7)/(5,3)/(6,6)——从它们右拐会变成顺时针绕场，而棋盘约定只能逆时针推进。改完 `_tmp/mapcheck2` 实测：`tiles=36 forks=4`，四个家仍然各自 36/36 可达。内核断言在 `CheckStraightOnlyAndPrediction`（普通三岔给直行+右拐两条边；打上力直标记后只剩直行；`PredictLanding` 跨过力直格三步落到预期节点）。
- **战斗回放的血条与状态数字条**（`Assets/Scripts/Board/CombatPlaybackView.cs`）：每一侧是「血条 + 护盾条 + 数字条」三层。数字条里从左到右是阵营标签、**大号当前生命**（血量 ≤30% 时底色转暗红）、以及**护盾 / 中毒 / 灼烧 / 再生**四个药丸；数值为 0 时药丸转灰、有值时按关键词配色点亮（配色与卡面同源）。伤害、治疗、护盾的跳字同时打在这条数字行右上角。血条上的小字只留「当前 / 上限」，避免与大号数字重复。
- **阶段事件池与事件专属牌**（`Assets/Game/Core/Match/MatchEvents.cs` + `BoardHudOverlayFactory.CreateEventView`）：停在事件格后按 `MonsterPhase` 从阶段池抽取事件，进入 `AwaitEvent`；选项由 `EventChoiceCommand` 结算。阶段①为探险委托 / 神秘饮料 / 未知小径，阶段②加入烧杀劫掠，阶段③为生化病毒 / 未知小径。动态碎片费用、胜场门槛、背包容量和指定传送目标都有内核校验；指定传送进入 `AwaitEventTarget`，地图点击完成。新增事件牌 `mystery_drink`、`murder_weapon`、`biovirus`、`mother`，其中 `mystery_drink` 是 1c 食物·事件牌（出售额外 +6），`murder_weapon` 按胜场增加伤害，`biovirus` 在战后转化双方背包 1c 牌，`mother` 按自身中毒层数增加最大生命并镜像再生；后两张不可出售。事件牌通过 `CardTag.Event` 与 `MatchEventCatalog.IsEventOnlyCard` 隔离出商店 / 奖励池。战斗增益走 `BattleModifier`/`CombatBonus`，杀戮时间的 PvP 胜场翻倍与碎片掠夺在 `ResolvePlayerEncounter` 结算。内核断言见 `CheckMatchEvent` / `CheckEventCardMechanics`。
- **棋盘层常驻双排卡槽带**（上排背包 10c / 下排战斗栏 4~10c）+ 自由拖拽 + 插入式重排 + **拖进专用出售区松手即卖**（无确认无撤销，拖出区外回弹）+ 悬停 tooltip（卡面信息统一走悬停，点选不再弹右固定详情面板）。**规格见 `棋盘层双栏卡槽UI与拖拽交互规格.md`**；这是本阶段最容易超时的一块，建议**第 1 周就做只有 4 张占位牌的可拖拽原型**并找真人试手感（风险登记册第 10 条的落地手段）。
- 主页面（`StartMenu` 是启动场景）：标题 + 开始游戏 / 设置 / 退出游戏；**「开始游戏」先弹模式选择**——正常模式（1 名真人 + 3 名 CPU）与**无CPU测试模式**（四个座位都由同一个玩家手动操作，用来验证规则、复现问题、排查 AI）。两种模式跑同一套规则与同一个内核，只差"谁来点骰子"。
- **准备房间**（`Assets/Scripts/UI/LobbyScreen.cs`，运行时挂在 `ready room` 场景上，不改场景资源）：4 个席位，本机真人固定占 1 席，其余席位可添加 CPU 并逐个挑风格（激进 / 理财 / 守护 / 狩猎）与难度（新手 / 普通 / 困难）；联机上线后同一条 `LobbyState.AddRemoteHuman` 路径换成客机真人即可。四个席位占满且真人全部准备后，「开始游戏」才可点 → 进入选地图页 → 选定后载入 `MainGame` 维度中转 → 中转场景按选择加载 `Map1` 或 `Map2`。无CPU测试模式跳过房间，直接进选地图页。
- **选地图与场景拆分**（`MapCatalog`）：`经典广场` 的 68 个地块全部烘焙在 `Map1`；`甜点回廊` 的 36 个地块全部烘焙在 `Map2`，复用与 `Map1` 相同的基底网格，地块中心落在网格单元中心、四枚棋子出生在各自 Home。运行时不再生成或替换地块，也不再绘制淡黄色可移动路径线。`MainGame` 只保留 `MapTransitController` 和可直接在编辑器编辑的 Canvas / Image / Text 中转组件，负责从选地图结果进入对应维度。甜点回廊草图是 11 × 9 的方格，有效格 36 个（奖励 12 / 商店 8 / 怪物 4 / 事件 4 / 传送 4 / 家 4），四个家分别落在 (2,3)/(6,3)/(6,7)/(2,7)，4 个传送门位于 (1,6)/(3,2)/(5,8)/(7,4)，停留时在全图其他传送门之间随机传送。`BoardMapLibrary` 仍提供力直格等规则数据，`MapDimensionSceneBuilder` 负责在编辑阶段把甜点回廊烘焙进 `Map2`；可用 `Tools/Project Art of All/Rebuild Map Dimension Scenes` 重建，`Validate Map Dimension Scenes` 校验地块数、基底网格、格心对齐、出生点、序列化 UI 与场景引用。
- **局内弹窗一律让开卡槽带**：战斗结算 / 自家停步 / Norma 选择 / 遭遇战 / 奖励 / 商店 / 事件七类弹窗的全屏遮罩只铺到卡槽带上沿，面板在剩余区域居中并按需缩放；卡槽带展开时让出整条带高、收起时只让出把手高度，展开/收起切换时已打开的弹窗跟着挪（`BoardHudOverlayFactory.FitAboveCardBand` + `BoardHudController.RefreshModalFit` 每帧复查）。弹窗开着时卡槽带仍可查看、可拖拽（规格 UI-2.5.5）。离线版式预览：`Assets/Editor/ModalLayoutPreview.cs`（`Tools/Preview Modal Layout` 或批处理 `ModalLayoutPreview.RenderBatch`，输出 `_tmp/modal_layout_expanded.png` / `_tmp/modal_layout_collapsed.png`）。
- **卡牌升级（融合）+ 两套卡表**（`Assets/Game/Core/Cards/CardDatabase.cs` + `CardDefinition.cs`）：`CardDefinition` 增加 `BaseId` / `IsUpgraded` / `Upgraded`，升级版 id 是基础版加 `+`、名字加 `+`、尺寸与标签继承、只写变了的部分（冷却 / 效果 / 光环 / 被动），一张牌只能升一次。拿到一张已经有的未升级同名牌时**原地融合**：`MatchController.AcquireOrUpgrade` 先找可升级副本（`PlayerCardCollection.FindUpgradableCopy`，同名牌最多一张升级版，已升级的牌不再吸收），找到就把那张牌替换成升级版并发 `CardUpgradedEvent(playerId, baseId, upgradedId, source)`（来源 `Shop` / `Reward` / `Event`），找不到才走原来的 `TryAddCard` 进背包。升级版不进随机池（`CardDatabase.All` 为 54 张基础牌，`AllDefinitions` 共 98 条）。第二套新增吉祥物/疾病词条、吸血、按卡骰值/护盾修正、按相邻价值、其他武器数与再生层数的动态光环、敌方施法触发、链锯首次使用后本场冷却基准减半并持续 3s，以及六六大顺/占位符7/占位符1的棋盘层价值成长。逐张对照见 `规则书/卡牌实现核对表.md`，内核断言在 `CheckCardDatabase` / `CheckCardMechanics` / `CheckSecondSetMechanics`。
- **卡牌严格口径修正**：`BagAndBattle` 只让棋盘层成长/经济被动从背包生效，战斗主动/被动/光环仍只读战斗栏；雪水净化器从背包或战斗栏每张独立产淡水、回收站从背包提供价值加成，铜锣烧/占位符1在玩家自己的回合结束成长。`AuraStat.DamageDiceModifier` 与 `PermanentHealingModifier` 把“武器伤害修正”和“恢复值修正”分开，避免磨刀石/鲨旋风污染治疗、淡水污染伤害。陷阱改为同格同类型可叠放并分别消耗；铁丝网禁行回合仍正常掷骰。回归在 `CheckCardStrictnessFixes` / `CheckBoardTraps`。
- **卡牌图鉴 + 战斗模拟完整卡池**：`CardCatalogMetadata` 统一提供 98 张 `AllDefinitions` 的尺寸、类型、正常/事件限定/融合升级分类与稳定排序。StartMenu 新增 `CardCodexView`：左侧三组筛选，右侧三列可滚动画廊，卡位显示名称、尺寸、词条、获取方式、价值和效果摘要，悬停复用统一 tooltip。战斗模拟卡牌库同步改为 98 张并放入滚动区，旧场景按 id 集合自愈重建。离线预览 `CardCodexPreview.RenderBatch` 输出 `_tmp/card_codex_preview.png`；探针 `CombatLabLibraryProbe.Run` 断言 rows=98 且含升级牌。
- **Norma 升级条件与选择 UI**：内核升级后仍进入 `AwaitNorma`，但真人不再由 `BoardGameplayController` 自动代选碎片路线。`BoardHudController.ShowNormaChoice` 弹出不可跳过的 `BoardNormaChoiceView`，列出下一级碎片/胜场阈值与当前值；选择后才提交 `SetNormaCommand` 并结束本回合。四角玩家卡用金色高亮当前锁定路线的 `当前/阈值`，场地信息卡显示 `升级条件：碎片 12/60（Lv.3 → Lv.4）`。`Map1/Map2` 的浮层由 `BakeGameplayUI` 烘焙；`NormaHudPreview.ProbeBatch` 验证烘焙后两个按钮均回调正确，`RenderBatch` 输出 `_tmp/norma_choice_preview.png`。
- **卡面不写效果 + 悬停窗照抄设计稿**（`Assets/Game/Core/Cards/CardDesignText.cs` + `Assets/Scripts/Board/CardTooltip.cs`）：卡槽带 / 商店行 / 卡组列表的牌面只留名字、`CardText.Meta`、价值徽标与相邻加成角标（`CardBandController.AddWidget` 里的 `Body` 写空串），效果一律悬停查看。悬停窗的效果行**逐行照抄 `卡牌设计稿/第一套卡牌.txt` 原文**：`CardDesignText` 按卡 id 存基础版与升级版两套行，`/` 前为基础版、`/` 后为升级版（`Resolve` 按 `IsUpgraded` 取），换行拆成子项；**整行以 `（` 开头的括注是写给实现者的解释（举例子、规则示例、词条补充），由 `CardDesignText.Lines` 滤掉、不进玩家读的正文**（原文留在 `RawLines`，核对表与断言用它），词条含义交给末尾的词条区；关键词解释在效果行里扫词、最多 4 条、正文里已经直接解释过的跳过（`CardTooltipText.ExplainedInBody`）。`CardText.Description` 优先取设计稿原文、再拼 `BoardNote`，只有设计稿外的自定义牌（`mystery_drink`）回退到 `CardText.GeneratedDescription`。面板宽从 736 加到 860：火堆那种带举例段的长句在窄面板里会把「）」挤成孤行。离线版式预览：`Assets/Editor/CardTooltipPreview.cs`（`Tools/Preview Card Tooltip` 或批处理 `CardTooltipPreview.RenderBatch`，输出 `_tmp/tooltip_preview_*.png`）。
- **陷阱（铁丝网 / 路障「出售时留在地块上」）**（`Assets/Game/Core/Match/BoardTrap.cs` + `MatchController.PlaceTrap`）：`BoardTrap` 挂在 `MatchState` 上（卡已经卖掉了，效果要按次数结算并参与状态哈希），两种：`Immobilize`（铁丝网，停留触发，2/3 回合禁行，一次性）与 `ForcedStop`（路障，经过就触发，3/4 次）。结算点：`TriggerImmobilizeTrap` 在停留时把 `MatchPlayerState.ImmobileRounds` 拉高并消耗陷阱；`TruncateAtForcedStopTrap` 把这次移动的路径截断在第一个强制停车格。掷骰后若 `ImmobileRounds > 0` 就跳过移动、回合结束（发 `PlayerImmobilizedEvent` / `BoardTrapTriggeredEvent`）。`BoardTrapCatalog.TryDescribe(baseCardId, upgraded, ...)` 维护数值；规则见 `大富翁层规则书.md` R-TRAP-001~005，内核断言在 `CheckBoardTraps`。
- **对局 UI 全部场景化**：`Map1` / `Map2` 的外层根节点统一为 `GameplayUI`，保留 `HUDCanvas` 和 `GameplayHUD`。场地信息、地块提示、四角玩家栏、事件流、卡槽带、暂停、设置、奖励、商店、事件、遭遇、战斗结果和卡牌详情都由场景中的真实 `Canvas / Image / Text / Button / MonoBehaviour` 组成；运行时只绑定回调和刷新数据。旧 `M3BoardUI`、`FocusPanel`、旧地块焦点控制器以及旧 `CardDrawerRoot` / `DrawerHandle` 已删除，避免与新版 `BoardTileTooltip` 和 `CardBand` 重复。可用 `Tools/Project Art of All/Rebake Gameplay UI` 重建，`Validate Gameplay UI` 校验所有序列化引用。
- **StartMenu UI 场景化**：`StartMenu` 的 `LeftMenuCanvas`、主菜单按钮、模式选择、设置面板和战斗模拟页均作为真实场景组件保存，`LeftMenuColumn.Awake` 不再删除和重建 Canvas，只重新绑定按钮与拖拽回调。菜单项由 `LeftMenuColumn.CreateMenuEntries` 数据驱动，新增项自动继承左侧列布局、依次滑入的入场动画和悬停动画；背景支持鼠标轻微视差。悬停灰底与命中区共用 `TrapezoidGraphic` 的同位、同尺寸、同斜切参数，并由 `ICanvasRaycastFilter` 按梯形逐点判定，右侧留白和右下斜角不响应指针。标题与选项的阴影由 `StartMenuTextEffect` 复制 Text 自身字形网格绘制：46% 黑核心向右下偏移，再叠加两层同字形偏移采样形成渐隐外沿，不是重复叠两遍文字。背景之上另有 `StartMenuSnowField` 轻雪层，固定生成 350 粒远/中/近三层软雪，带阵风、鼠标视差和左侧文字区降亮，共用一张程序化软圆贴图与单个 UI Graphic；`StartMenuPreview.RenderBatch` 输出 0s / 2s / 5s 三张雪场预览。`StartMenuBgm` 使用独立循环 `AudioSource` 播放 `Resources/StartMenu/StartMenuBgm.ogg`，以 0.65 音量和 1.2 秒淡入启动，不与悬停音效共用音源。可用 `Tools/Project Art of All/Rebake Start Menu UI` 重建，`Validate Start Menu UI` 校验场景层级、序列化引用、命中区几何、雪场配置、背景音乐与悬停音效。
- **全局 Esc 设置入口**：`GlobalSettingsOverlay` 以 `DontDestroyOnLoad` 画布承载 `GameSettingsPanel`；除 `StartMenu`、`MainGame` 和 `SceneTransitionOverlay` 进行中的跨场景加载外，任意页面按 Esc 均打开/关闭同一份设置面板，样式暂与 Start Menu 共用。准备房间中打开时临时解锁鼠标，关闭后恢复原锁定状态；各页面原有 Esc 返回/暂停分支已移除。
- **商店 / 奖励的随机池覆盖全部基础牌 + 模拟战斗卡牌库自愈**：`MatchController.CreateRandomDefinitions` 直接取 `CardDatabase.All`（54 张基础牌），并过滤所有 `MatchEventCatalog.IsEventOnlyCard` 事件牌，所以新加进卡表的普通牌自动进商店与奖励二选一。模拟战斗页按 `CardDatabase.All` 比对并重建旧卡牌库；回归探针已同步到 54 张基础牌 / 98 张完整定义。
- **移动规则（`MapGraph.LegalNextNodes`，R-MAP-002）**：走廊（只有前后两格）只有一个前进方向、不能折返；岔路口**只允许「直行」或「右拐」**，两者都在时由玩家选（R-MOVE-004）；**没有直行时直接右拐，不询问**；连右拐都没有（地图上出现只能左拐的形状）时退回唯一可行方向，避免卡死。方向由 `(row, column)` 网格位移判定：`right = (dc, -dr)`。**开局特例**：每位玩家在自家 Home 上的**第一次移动**不给选择，强制走该格的逆时针邻格（`MapGraph.CounterClockwiseNeighbour`，按棋盘中心的极角取最小正角差）——`MatchController.ForcedFirstStepNodeId()` 只在 `!HasMoved && CurrentNode == HomeNode` 时返回该格，`MovementSolver.FindStopCandidates/FindPaths` 收到它后第一步不再分叉，`MatchController.LegalNextNodes` 对 UI/CPU 也只暴露这一条边，所以不会弹选择框；`CheckFirstMoveFromHome` 已断言「开局第一步只能走逆时针」并验证真实移动事件落点。`Tests/Game.Core.Checks` 的 `CheckSceneMapTeleport` 已按这条口径断言「每个岔口的可选项都必须是直行或右拐」。注意：这是一条**单向交通**规则，环形地图里必须左拐才能进的支路会变成永远走不到的格（经典广场 60/68、甜点回廊 26/36 每个家如此），按用户决定先不动地图。
- 设置（帧率上限、卡槽缩放、镜头跟随、音量）与局内暂停菜单，`PlayerPrefs` 持久化。
- **开发者模式**：`GameSettings.DeveloperMode` 持久化在设置面板。开启后棋盘显示 1–12 步数调试按钮、测试信息开关和「图鉴」入口；游戏内图鉴卡位出现「获得」按钮，通过 `GrantCardCommand` 发给当前真人玩家，保留正常容量校验、融合升级与事件流，不推进回合。旧场景的设置面板和棋盘入口均运行时自愈创建。
- **PvP 只结算胜场**：`MatchController.ResolvePlayerEncounter` 不再转移碎片；胜者 `Wins +1`，败者 `Wins -1` 且下限为 0，平局双方不变。`AddWins` 发布实际变化量，避免 0 胜场时发出虚假的 `-1` 事件。回归探针覆盖 3→4 / 3→2 与 0 下限。
- **阶段③即 Boss 阶段**：Boss 身份完全由 `MatchState.MonsterPhase == Late` 与“怪物类地块”共同推导，不再维护 `bossNodes` 或击败后恢复状态。阶段③所有怪物遭遇使用 10 碎片池与 `+3` 胜场，胜利后池不消耗；`BoardTileView` 用 `MaterialPropertyBlock` 切换阶段③视觉，悬停说明、战斗标题和 CPU 观测统一读取 `MonsterPhase`。CPU 在 Norma 已达标时优先 Home，并在阶段③降低旧的碎片路线偏好，避免永久 Boss 奖励把 AI 困在无法完成的碎片阈值上。
- **验收**：一个没看过文档的人能自己玩完一整局；且**能只靠拖拽把一张牌从背包换到战斗栏、拖到区外自动回弹、并看到相邻加成从"未生效"变"生效"**（出售是终态，**没有撤销**，见 `棋盘层双栏卡槽UI与拖拽交互规格.md` §4）。

### M5 · CPU 对手与平衡（4 周）："能一个人玩了"
- 现状（已实现）：内核 `Assets/Game/Core/Match/` 下的 `CpuPersonality.cs` / `CpuObservation.cs` / `CpuBrain.cs` / `CpuMatchRunner.cs`。AI 只读 `CpuObservation`（公共状态 + 自己的卡槽），只通过 `MatchController.Submit` 发命令，`Tests/Game.Core.Checks` 的 `AssertCpuInformationSetIsClosed()` 证明它拿不到对手背包。
- 决策链：装备规划 → 落点评分（自家 home 升级 / 怪物风险收益 / 奖励 / 商店 / Warp 负面 / 埋伏玩家的 6 次 `CombatSimulation` 采样期望）→ Norma 路线按剩余阈值与收入估算。
- 四人格按座位确定性分配（激进 / 理财 / 守护 / 狩猎）；难度只缩放同一套权重的噪声，设置页可切（`GameSettings.CpuDifficultyLevel`）。
- 思考延迟 0.8~1.5 秒随机（`CpuThinkMinSeconds` / `CpuThinkMaxSeconds`），决策本身在 300ms 内。
- 验收数据（`dotnet run --project Tools/MatchSim -c Release -- --brains --matches 100 --seed 20261031`）：100/100 自然结束、0 卡死，中位 **60 圈**（26~123），平均 64.5 圈 / 256.6 回合，每局装配 6.3 次、商店成交 22.2 次；座位胜率 30.0% / 19.0% / 26.0% / 25.0%，路线 碎片 20.9% / 胜场 79.1%。
- 未达成：普通难度对新手 ~50%、困难 ~75% 需要真人数据；碎片路线占比 20.9%，仍明显低于胜场路线，等 BalanceSim 报告与真人试玩后再调。
- BalanceSim 出第一份平衡报告，按报告调数值（这 4 周里至少 1 周纯调数值）。
- **验收**：3 个 CPU 在同一局里表现出可区分的行为差异；AI 普通难度对新手胜率 ~50%，困难 ~75%；日常 100 局全部自然结束，新 Norma 表下当前中位圈数为 60。**此时可以开始做 Demo 给朋友玩。**

### M6 · 联机（6 周）："能一起玩了"
- FishNet 接入、主机权威、房间、Steam Lobby、重连、超时托管、异常用例 30 条。
- **注意**：M6 的前提是"单机已经在跑主机权威内核 + 命令流"，所以这 6 周不包含任何规则改造。如果此时发现规则里有"单机特供分支"，M6 立刻膨胀一倍。
- **验收**：4 人跨网络连续 20 局，无不同步、无卡死、断线 30s 内可恢复；同一 seed 下"单机 1+3CPU"与"联机 4 真人喂同一命令流"产生完全相同的事件流哈希。

### M7 · 内容量产 + 打磨（8 周+）
- 卡牌从 7 张扩到 40～60 张（数据配置，每张 3 分钟）。
- 2～3 张地图、可选角色、事件地块。
- 美术替换占位图、音效音乐、胜利动画、本地化、教程关。
- **验收**：Steam Playtest / Demo 可发布。

### 关键路径与压缩建议

- **关键路径**：M1（行动）→ M2（战斗）→ M4（表现）→ M5（CPU）。**到"可玩单机 Demo"为止只有这四步**（约 20 周，3 人配置）。M6（联机）是阶段 B 的第一站，不在阶段 A 的关键路径上。卡牌数量、美术、事件地块都是并行可加的尾巴。
- **想更快看到 demo**：M1+M2 用纯文字先跑通（控制台就能玩），直接跳 M4 做"单机可玩" → 约 16 周出可玩 Demo，拿反馈再决定 M6 的规格。
- **单人全栈**：上面每阶段 ×1.6～1.8，总量 14～18 个月。**建议单人版先砍联机 + 砍美术自制（用商用素材包），把时间全砸在 M1/M2/M4/M5。**

### 团队配置对照

| 配置 | 人 | 到 EA 周期 | 说明 |
|---|---|---|---|
| 最小可行 | 1 程序 + 1 美术（外包） | 12～14 个月 | 策划由程序兼，数值靠 BalanceSim 硬调 |
| 推荐 | 1 主程 + 1 玩法程序 + 1 美术 | 9～10 个月 | 本文档基准 |
| 加速 | +1 内容策划（专做卡牌/数值） | 7～8 个月 | 卡牌数量是这款游戏的内容护城河 |

---

## 14. 风险登记册

| # | 风险 | 概率 | 影响 | 缓解措施 |
|---|---|---|---|---|
| 1 | 规则写进 MonoBehaviour，联机阶段重写 | 高 | 致命 | §3 纯 C# 内核 + asmdef 强制隔离，第 1 周就立 |
| 2 | 战斗静默不同步（浮点/遍历顺序） | 中 | 致命 | 禁用 float、事件确定排序、每局比对状态哈希、CI 回归 |
| 3 | 卡牌数量上不去（每张卡改代码） | 高 | 高 | 组成式效果系统 + 卡牌编辑器窗口（M2 就必须做） |
| 4 | 数值失衡（某条升级路线/某张卡无敌） | 高 | 高 | BalanceSim 十万局离线跑 + 战斗贡献统计 |
| 5 | 联机异常路径没覆盖，玩家卡死 | 中 | 高 | 30 条异常用例清单 + 全员超时兜底 + AI 托管 |
| 6 | 单局太长（回合数过多导致疲） | 中 | 中 | 全局发碎片 + 强制 6 级结束 + 可配"短局"模式；用 BalanceSim 盯平均局时长 |
| 7 | 大富翁"运气感"压过"构筑感" | 中 | 中 | 让卡牌能改骰子（+1 步/重掷/转向）、让玩家有"选择方向"的权力；这既是玩法也是卖点 |
| 8 | Scope 膨胀（先做联机再做内容） | 高 | 中 | 锁定"单机 40 张卡 + 2 地图"为 EA 内容底线，联机在 M6 前不碰 |
| 9 | 美术成本超支 | 中 | 中 | 卡面用"图标 + 程序化边框"而不是全手绘插画；地图用 Tile 模块化 |
| 10 | UI 卡牌拖拽体验差（手感问题） | 中 | 中 | 尽早做 M4 的可拖拽原型，找真人测试，别做完再调 |

---

## 15. 性能与平台目标

**性能目标（这游戏不应该有性能问题，但要有底线）**

- 60 FPS / 1080p，Steam Deck 上 40 FPS+。
- 战斗期间 GC Alloc = 0（事件用 struct/池化 List，MemoryPack 零分配）。
- 单局内存 < 300 MB。
- 载入地图 < 2s（Addressables 预加载 + 地图 shader 预热）。

**平台**
- 首发：Windows（Steam），Steam Deck 验证（手柄 + 触屏都要能用）。
- 架构上不锁定平台；触屏支持在 M4 顺手做（uGUI 一套代码）。

---

## 16. 本周就能开始的 10 件事（Checklist）

- [ ] 1. 建 Git 仓库 + Unity 6 LTS 项目 + `.gitattributes` + LFS。
- [ ] 2. 按 §12 建目录与 asmdef，`Game.Core` 里放一个 `Dice.cs` 验证没有 UnityEngine 引用。
- [ ] 3. 写 `Game.Core.csproj`，跑通 `dotnet test`。
- [ ] 4. 实现 `Pcg32`，写分布测试（1D6 × 100k，误差 < 1%）。
- [ ] 5. 用纸笔画出第一张地图：18～24 个节点、2 个岔路、2 组传送、4 个 home，拍照存档。
- [ ] 6. 通读 §1 列出的五份规则书，把编码前仍需拍板的点记下来（数值已全部在规则书里，不要另起一份口径）。
- [ ] 7. 定义 `GameEvent` 列表（20 条以内），和美术/自己约定"每个事件配一个表现"。
- [ ] 8. 实现 `CombatSim.Tick()` 的最小版：2 张卡（打击/防御）+ 血条，纯控制台输出战斗日志。
- [ ] 9. 把 7 张示例卡写成 `CardDefinition` 的 SO 资产（哪怕字段先空一半）。
- [ ] 10. 建 `BalanceSim` 空项目，占位 `dotnet run` 能打印"还没实现"。

> 第 8 条是整份计划的心理锚点：**在纯控制台里看到"打击 1D6=4，敌人 HP 20→16"的那一刻，说明架构方向是对的**；此时再谈美术才有意义。

---

## 17. 玩法钩子对技术的含义

看设计，这款游戏的"钩子"是：

> **大富翁的运气外壳 + 卡槽构筑内核**，用"骰子"把两者缝在一起（战斗伤害是 1D6，移动也是骰子，卡牌还能改骰）。

这个定位对技术上意味着：

1. **骰子必须"可视化"**：每次投骰要有明确的骰子动画和点数展示，这是玩家能理解"构筑为什么有效"的唯一窗口。
2. **卡牌必须能作用于骰子**：这是本作最独特的空间，建议专门做一类"骰子修正卡"（重投、+1、转向、双倍、锁定点数），它同时服务移动和战斗，是设计上的高杠杆点。
3. **单局时长必须可控**：同类游戏（大富翁类）死于"3 小时一局"。建议目标 **25～40 分钟/局**，用 BalanceSim 当作硬指标盯住。

---

## 附录 A：卡牌数据表模板（CSV）

> 下面几行只演示**字段怎么填**，不是真实卡表。真实数值以两套 `卡牌设计稿`、`战斗与卡牌系统规格书.md` §9 与 `卡牌构筑规则书.md` 第 11 章为准。

| id | name_zh | cost | cd_sec | category | scope | trigger | op1 | amount1 | target1 | op2 | amount2 | sell_price | text_zh |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| strike | 打击 | 1 | 3 | Attack | BattleSlot | OnCast | DealDamage | 1D6 | Enemy | | | 2 | 造成 1D6 伤害 |
| defend | 防御 | 1 | 3 | Skill | BattleSlot | OnCast | GainShield | 1D6 | Self | | | 2 | 获得 1D6 护盾 |
| poison | 剧毒 | 2 | 3 | Skill | BattleSlot | OnCast | ApplyPoison | 1D4 | Enemy | | | 4 | 造成 1D4 中毒 |
| luck | 好运 | 1 | 0 | Ability | BattleSlot | Passive | GainDiceModifier | 2 | AdjacentRightAtk | | | 3 | 右侧相邻攻击牌 +2 |
| pasture | 草场 | 1 | 0 | Finance | Passive | OnActionEnd | GainShard | 1 | Self | | | 5 | 每次行动后 +1 碎片 |
| ticket | 车票 | 1 | 0 | Consumable | Sell | OnSell | TeleportToHome | 0 | Self | | | 1 | 出售时立即回 home |
| extort | 敲诈 | 1 | 0 | Trap | Sell | OnSell | PlaceTrap | 5 | SelfTile | | | 1 | 留下陷阱，他人踩到付 5 碎片 |

## 附录 B：核心测试清单（M2 结束前必须有）

| 测试 | 断言 |
|---|---|
| RNG 分布 | 1D6 × 100k，每面 16.67% ± 1% |
| 确定性 | 同 seed 同命令流 → 事件流 SHA256 相同 |
| 战斗收敛 | 任意合法卡组对战 10k 局全部在 60s 内结束（硬平局兜底） |
| 超时惩罚 | 纯盾 vs 纯输出：20s 后惩罚被护盾吸收，由有效生命（生命+护盾）决定谁先倒下，约 27~30s 分出胜负；两个同血池纯盾 build → 60s 平局 |
| 平局 | 构造双方同 tick 归零 / 拖满 3600 tick → 均判平局且双方资源不变 |
| CD 正确性 | 3s 卡在 180/360/540 tick 释放 |
| 相邻修正 | 好运右侧是打击 → 伤害 = 投骰 + 2；左侧是打击 → 无修正 |
| 槽位溢出 | 2c 卡放在第 10 格必须被拒绝 |
| 移动边界 | 图上前进 200 步永不 null/越界 |
| 存档往返 | Save → Load → 状态哈希一致 |
| 断线重连 | 任意时刻快照恢复后 20 步内与主机哈希一致 |
| 升级 | 碎片/胜场双轨都能升到 6 级并触发胜利 |
| 血量作用域 | `PlayerState` 里不存在 HP 字段；战斗结束返回的结果对象里也不含护盾 |
