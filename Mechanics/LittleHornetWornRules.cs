using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using SilksongMod.Cards;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 【佩戴】词条一等核心规则与「期望佩戴清单 + 事件驱动强制对账」引擎。
/// - 期望清单 = 初始 6 张牌（攻击/冲刺/跳跃/下劈/缚丝/蓄力攻击）+ 当前装备在纹章槽位的白/红/蓝/黄牌；
/// - 其中初始「攻击」与临时形态「冲刺攻击」视为同一个逻辑槽位（绝不因变形成冲刺攻击而重复刷出攻击）；
/// - 战斗开始时全部【佩戴】牌直接置入手牌（不占用第一回合常规抽牌）；
/// - 事件驱动对账（不使用 _Process 每帧轮询）：Hand/Play 之外任意牌堆或彻底消失的槽位实例，
///   优先捞回原实例（保留下劈费用递增等战斗内状态），原实例彻底消失时才按战斗初始化原型重建；
/// - 满 14 张手牌时，将手牌末尾最后获得的非【佩戴】牌送回抽牌堆顶；全手牌皆【佩戴】时安全中止；
/// - 局外防删/防变形由 Patches/HornetWornPatches.cs 绑定【佩戴】关键词统一拦截；
/// - 全程无随机数，所有客户端按相同事件顺序执行，联机确定性安全。
/// </summary>
public static class LittleHornetWornRules
{
    private const int MaxReconcilePasses = 8;

    private sealed class WornSlot
    {
        public string Key = string.Empty;

        /// <summary>战斗内重建实例时使用的规范原型（必须是 ModelDb 规范/不可变卡牌）。</summary>
        public CardModel PrototypeCanonical = null!;

        /// <summary>初始牌槽位对应的具体类型；装备槽位为 null（按 DeckVersion / Id 匹配）。</summary>
        public Type? InitialType;

        /// <summary>该槽位对应牌组中的牌（若有），用于重建实例时继承 DeckVersion 关联。</summary>
        public CardModel? DeckVersion;

        /// <summary>「攻击」与「冲刺攻击」共用的特殊逻辑槽位。</summary>
        public bool IsAttackSlot;

        /// <summary>「蓄力」与「蓄力攻击」共用的特殊逻辑槽位。</summary>
        public bool IsChargeSlot;

        /// <summary>下劈槽位：匹配任意纹章下劈基类。</summary>
        public bool IsDiveSlot;

        /// <summary>缚丝槽位：匹配任意纹章缚丝基类。</summary>
        public bool IsBindSlot;

        /// <summary>当前台账认定的槽位活跃实例（用于防止旧牌归还产生重复副本）。</summary>
        public CardModel? ActiveInstance;

        public bool Matches(CardModel? card)
        {
            if (card == null)
            {
                return false;
            }

            if (IsAttackSlot)
            {
                return card is LittleHornetCrestAttackCard or LittleHornetCrestDashAttackCard;
            }

            if (IsChargeSlot)
            {
                return card is LittleHornetCharge or LittleHornetCrestChargeAttackCard;
            }

            if (IsDiveSlot)
            {
                return card is LittleHornetCrestDiveCard;
            }

            if (IsBindSlot)
            {
                return card is LittleHornetCrestBindCard;
            }

            if (InitialType != null)
            {
                return card.GetType() == InitialType;
            }

            if (DeckVersion != null && ReferenceEquals(card.DeckVersion, DeckVersion))
            {
                return true;
            }

            return card.Id == PrototypeCanonical.Id;
        }
    }

    private sealed class WornLedger
    {
        public ICombatState? CombatState;
        public List<WornSlot> Slots { get; } = [];
        public bool Reconciling;
        public bool ReconcileRequested;
    }

    private static readonly ConditionalWeakTable<Player, WornLedger> Ledgers = new();
    private static int _internalCrestDeckSwapDepth;

    /// <summary>内部白名单守卫：切换纹章时局外替换牌组 3 张核心专属牌期间为 true。</summary>
    public static bool IsInternalCrestDeckSwapActive => _internalCrestDeckSwapDepth > 0;

    /// <summary>在内部白名单守卫内执行切换纹章的核心牌替换（绕过【佩戴】防删/防变形、卡池锁定与唯一性拦截）。</summary>
    public static void RunInternalCrestDeckSwap(Action action)
    {
        _internalCrestDeckSwapDepth++;
        try
        {
            action();
        }
        finally
        {
            _internalCrestDeckSwapDepth = Math.Max(0, _internalCrestDeckSwapDepth - 1);
        }
    }

    /// <summary>切换纹章时旧/新纹章核心专属牌是否属于同一类别（普通攻击 / 下劈 / 缚丝）。</summary>
    public static bool IsCrestCoreCardSwapPair(CardModel? original, CardModel? replacement)
    {
        return (original is LittleHornetCrestAttackCard && replacement is LittleHornetCrestAttackCard)
               || (original is LittleHornetCrestDiveCard && replacement is LittleHornetCrestDiveCard)
               || (original is LittleHornetCrestBindCard && replacement is LittleHornetCrestBindCard);
    }

    // ===== 统一判定与期望清单接口 =====

    /// <summary>
    /// 统一判定：该牌当前是否带有【佩戴】词条。
    /// 优先读取运行时关键词；读档/战斗克隆后动态关键词可能尚未重新附加，此时回退检查
    /// 玩家当前激活纹章槽位中是否装备了该牌（按牌组唯一性以 ModelId 对应唯一牌组实例）。
    /// </summary>
    public static bool IsWorn(CardModel? card)
    {
        return SilkKeywords.HasWorn(card) || IsCardEquippedInActiveCrest(card);
    }

    /// <summary>判断卡牌是否因装备在当前激活纹章槽位而视为【佩戴】。</summary>
    public static bool IsCardEquippedInActiveCrest(CardModel? card)
    {
        if (card == null || !card.IsMutable)
        {
            return false;
        }

        Player? owner = card.Owner;
        if (owner == null || !LittleHornetRules.IsLittleHornetPlayer(owner))
        {
            return false;
        }

        string? deckEntry = null;
        if (card.Pile?.Type == PileType.Deck)
        {
            deckEntry = card.Id.Entry;
        }
        else if (card.DeckVersion != null)
        {
            deckEntry = card.DeckVersion.Id.Entry;
        }
        else if (card is ILittleHornetCrestSlotCard)
        {
            deckEntry = card.Id.Entry;
        }

        if (string.IsNullOrEmpty(deckEntry))
        {
            return false;
        }

        LittleHornetCrestRelic? activeCrest = LittleHornetCrestRules.GetActiveCrest(owner);
        return activeCrest != null && activeCrest.IsCardEquipped(deckEntry);
    }

    /// <summary>
    /// 返回当前激活纹章槽位中已装备的白/红/蓝/黄牌（牌组实例），供【佩戴】台账与 UI 复用。
    /// </summary>
    public static IReadOnlyList<CardModel> GetEquippedSlotWornTemplates(Player? player)
    {
        LittleHornetCrestRelic? activeCrest = LittleHornetCrestRules.GetActiveCrest(player);
        return activeCrest?.GetEquippedDeckCards(player) ?? Array.Empty<CardModel>();
    }

    /// <summary>
    /// 期望佩戴清单：初始 6 张牌（规范模板）+ 当前装备在纹章槽位的白/红/蓝/黄牌。
    /// 供后续 UI / 校验 / 槽位系统复用。
    /// </summary>
    public static IReadOnlyList<CardModel> GetExpectedWornTemplates(Player? player)
    {
        List<CardModel> templates = [];
        LittleHornetCrestRelic? crest = LittleHornetCrestRules.GetActiveCrest(player);
        if (crest != null)
        {
            AddCanonicalIfExists(templates, LittleHornetCrestRules.GetCanonicalCardForType(crest.AttackCardType));
            templates.Add(ModelDb.Card<LittleHornetDash>());
            templates.Add(ModelDb.Card<LittleHornetJump>());
            AddCanonicalIfExists(templates, LittleHornetCrestRules.GetCanonicalCardForType(crest.DiveCardType));
            AddCanonicalIfExists(templates, LittleHornetCrestRules.GetCanonicalCardForType(crest.BindCardType));
            templates.Add(ModelDb.Card<LittleHornetCharge>());
        }

        if (player != null)
        {
            templates.AddRange(GetEquippedSlotWornTemplates(player));
        }

        return templates;
    }

    private static void AddCanonicalIfExists(List<CardModel> templates, CardModel? canonical)
    {
        if (canonical != null)
        {
            templates.Add(canonical);
        }
    }

    /// <summary>【佩戴】装备联动：白/红/蓝/黄牌装备进纹章槽位时附加【佩戴】关键词（初始牌已是常驻词条）。</summary>
    public static void MarkEquippedCardWorn(CardModel? card)
    {
        if (card == null || !card.IsMutable || SilkKeywords.HasWorn(card))
        {
            return;
        }

        card.AddKeyword(SilkKeywords.WornKeyword);
    }

    /// <summary>【佩戴】卸下联动：白/红/蓝/黄牌从纹章槽位卸下时解除【佩戴】关键词（初始牌永久保留【佩戴】）。</summary>
    public static void ClearEquippedCardWorn(CardModel? card)
    {
        if (card == null || !card.IsMutable || card is ILittleHornetInitialCard || !SilkKeywords.HasWorn(card))
        {
            return;
        }

        card.RemoveKeyword(SilkKeywords.WornKeyword);
    }

    /// <summary>
    /// 内部白名单变形：仅允许「攻击 ↔ 冲刺攻击」与「蓄力 ↔ 蓄力攻击」两组共享逻辑槽位的内部形态切换，
    /// 其余针对【佩戴】牌的 CardCmd.Transform 一律视为外部变形拦截。
    /// </summary>
    public static bool IsInternalWornTransform(CardModel? original, CardModel? replacement)
    {
        return (original is LittleHornetCrestAttackCard && replacement is LittleHornetCrestDashAttackCard)
               || (original is LittleHornetCrestDashAttackCard && replacement is LittleHornetCrestAttackCard)
               || (original is LittleHornetCharge && replacement is LittleHornetCrestChargeAttackCard)
               || (original is LittleHornetCrestChargeAttackCard && replacement is LittleHornetCharge)
               || (IsInternalCrestDeckSwapActive && IsCrestCoreCardSwapPair(original, replacement));
    }

    // ===== 台账初始化 =====

    /// <summary>战斗开始时初始化本场战斗的【佩戴】槽位台账（由初始遗物 BeforeCombatStart 调用）。</summary>
    public static void InitializeCombatLedger(Player player)
    {
        if (player == null || player.Creature == null)
        {
            return;
        }

        WornLedger ledger = Ledgers.GetValue(player, _ => new WornLedger());
        ledger.Slots.Clear();
        ledger.CombatState = player.Creature.CombatState;
        ledger.Reconciling = false;
        ledger.ReconcileRequested = false;

        PlayerCombatState? pcs = player.PlayerCombatState;
        if (pcs == null)
        {
            return;
        }

        // 读档后动态关键词可能缺失：为当前激活纹章已装备牌的战斗实例补齐【佩戴】关键词。
        ApplyWornKeywordToEquippedCombatCards(player, pcs);

        // 初始 6 个逻辑槽位：攻击↔冲刺攻击共用 initial:attack；蓄力↔蓄力攻击共用 initial:charge；
        // 普通攻击 / 下劈 / 缚丝均按当前激活纹章动态取对应专属牌类型。
        LittleHornetCrestRelic? crest = LittleHornetCrestRules.GetActiveCrest(player);
        AddInitialSlot(ledger, player, pcs, "initial:attack",
            LittleHornetCrestRules.GetCanonicalCardForType(crest?.AttackCardType),
            crest?.AttackCardType,
            isAttackSlot: true);
        AddInitialSlot(ledger, player, pcs, "initial:dash",
            ModelDb.Card<LittleHornetDash>(),
            typeof(LittleHornetDash));
        AddInitialSlot(ledger, player, pcs, "initial:jump",
            ModelDb.Card<LittleHornetJump>(),
            typeof(LittleHornetJump));
        AddInitialSlot(ledger, player, pcs, "initial:dive",
            LittleHornetCrestRules.GetCanonicalCardForType(crest?.DiveCardType),
            crest?.DiveCardType,
            isDiveSlot: true);
        AddInitialSlot(ledger, player, pcs, "initial:bind",
            LittleHornetCrestRules.GetCanonicalCardForType(crest?.BindCardType),
            crest?.BindCardType,
            isBindSlot: true);
        AddInitialSlot(ledger, player, pcs, "initial:charge",
            ModelDb.Card<LittleHornetCharge>(),
            typeof(LittleHornetCharge),
            isChargeSlot: true);

        // 当前装备在纹章槽位的白/红/蓝/黄牌（由激活纹章的持久化槽位数据提供）。
        IReadOnlyList<CardModel> equipped = GetEquippedSlotWornTemplates(player);
        for (int i = 0; i < equipped.Count; i++)
        {
            CardModel? template = equipped[i];
            if (template == null)
            {
                continue;
            }

            CardModel canonical = template.IsCanonical ? template : ModelDb.GetById<CardModel>(template.Id);
            if (canonical == null)
            {
                continue;
            }

            CardModel? deckVersion = template.DeckVersion
                                     ?? (template.Pile?.Type == PileType.Deck ? template : null);
            WornSlot slot = new()
            {
                Key = $"equipped:{i}:{canonical.Id.Entry}",
                PrototypeCanonical = canonical,
                InitialType = null,
                DeckVersion = deckVersion,
                IsAttackSlot = false,
            };
            slot.ActiveInstance = FindBestMatchingInstance(pcs, player, slot);
            ledger.Slots.Add(slot);
        }
    }

    private static void ApplyWornKeywordToEquippedCombatCards(Player player, PlayerCombatState pcs)
    {
        foreach (CardModel card in pcs.AllCards)
        {
            if (card == null || card.Owner != player || !card.IsMutable || card is ILittleHornetInitialCard)
            {
                continue;
            }

            if (SilkKeywords.HasWorn(card))
            {
                continue;
            }

            if (IsCardEquippedInActiveCrest(card))
            {
                card.AddKeyword(SilkKeywords.WornKeyword);
            }
        }
    }

    private static void AddInitialSlot(
        WornLedger ledger,
        Player player,
        PlayerCombatState pcs,
        string key,
        CardModel? prototypeCanonical,
        Type? initialType,
        bool isAttackSlot = false,
        bool isChargeSlot = false,
        bool isDiveSlot = false,
        bool isBindSlot = false)
    {
        if (prototypeCanonical == null)
        {
            Log.Warn($"[SilksongMod] 初始化【佩戴】槽位 {key} 失败：未找到当前纹章对应的规范卡牌原型。");
            return;
        }

        WornSlot slot = new()
        {
            Key = key,
            PrototypeCanonical = prototypeCanonical,
            InitialType = initialType,
            IsAttackSlot = isAttackSlot,
            IsChargeSlot = isChargeSlot,
            IsDiveSlot = isDiveSlot,
            IsBindSlot = isBindSlot,
        };
        slot.DeckVersion = pcs.AllCards
                               .FirstOrDefault(card => card != null
                                                       && card.DeckVersion != null
                                                       && slot.Matches(card))
                               ?.DeckVersion
                           ?? player.Deck.Cards.FirstOrDefault(card => slot.Matches(card));
        slot.ActiveInstance = FindBestMatchingInstance(pcs, player, slot);
        ledger.Slots.Add(slot);
    }

    private static CardModel? FindBestMatchingInstance(PlayerCombatState pcs, Player owner, WornSlot slot)
    {
        CardModel? bestHand = null;
        CardModel? bestPlay = null;
        CardModel? bestOther = null;
        foreach (CardModel card in pcs.AllCards)
        {
            if (card == null
                || card.Owner != owner
                || card.HasBeenRemovedFromState
                || card.Pile == null
                || !slot.Matches(card))
            {
                continue;
            }

            switch (card.Pile.Type)
            {
                case PileType.Hand:
                    bestHand ??= card;
                    break;
                case PileType.Play:
                    bestPlay ??= card;
                    break;
                default:
                    bestOther ??= card;
                    break;
            }
        }

        return bestHand ?? bestPlay ?? bestOther;
    }

    // ===== 战斗开始：所有【佩戴】牌直接置入手牌（不吞第一回合抽牌）=====

    /// <summary>
    /// 战斗开始（NPlayerHand 与抽牌堆初始化就绪后，Hook.BeforeCombatStart 时机）：
    /// 初始化台账并把抽牌堆中的全部【佩戴】牌一次性移入手牌；第一回合后续仍按原版抽 5 张（手牌上限内另加）。
    /// </summary>
    public static async Task DeliverWornCardsToHandAtCombatStartAsync(Player player)
    {
        if (player == null || player.Creature == null)
        {
            return;
        }

        InitializeCombatLedger(player);

        ICombatState? combatState = player.Creature.CombatState;
        PlayerCombatState? pcs = player.PlayerCombatState;
        if (combatState == null || pcs == null)
        {
            return;
        }

        if (!Ledgers.TryGetValue(player, out WornLedger? ledger) || ledger == null || ledger.Slots.Count == 0)
        {
            return;
        }

        List<CardModel> toHand = [];
        ledger.Reconciling = true;
        try
        {
            foreach (WornSlot slot in ledger.Slots)
            {
                List<CardModel> matches = CollectLiveMatches(pcs, player, slot);
                CardModel? active = ResolveActive(slot, matches);
                if (active == null)
                {
                    active = RebuildInstance(combatState, player, slot);
                }
                else
                {
                    slot.ActiveInstance = active;
                }

                PileType? pileType = active.Pile?.Type;
                if (pileType == PileType.Hand || pileType == PileType.Play)
                {
                    continue;
                }

                if (pileType == null || pileType == PileType.Draw)
                {
                    if (!await EnsureHandRoomForWornAsync(player, pcs))
                    {
                        // 全手牌皆为【佩戴】牌或无法挤出：安全中止。
                        break;
                    }

                    toHand.Add(active);
                }
                // Discard / Exhaust 中的实例交由下方 ReconcileWornCardsAsync 统一处理（同样先腾位再回手）。
            }

            if (toHand.Count > 0 && !CombatManager.Instance.IsOverOrEnding)
            {
                bool skipVisuals = NCombatRoom.Instance == null || TestMode.IsOn;
                await CardPileCmd.Add(toHand, PileType.Hand, CardPilePosition.Bottom, null, skipVisuals);
            }
        }
        finally
        {
            ledger.Reconciling = false;
            ledger.ReconcileRequested = false;
        }

        await ReconcileWornCardsAsync(player);
    }

    private static CardModel RebuildInstance(ICombatState combatState, Player player, WornSlot slot)
    {
        // 蓄力逻辑槽位：若重建时正处于蓄力态，原型应为「蓄力攻击」而非初始「蓄力」。
        CardModel prototype = slot.PrototypeCanonical;
        if (slot.IsChargeSlot && LittleHornetChargeRules.IsCharging(player))
        {
            prototype = LittleHornetCrestRules.GetActiveCanonicalCard(player, LittleHornetCrestCardKind.ChargeAttack)
                        ?? prototype;
        }

        CardModel rebuilt = combatState.CreateCard(prototype, player);
        if (slot.DeckVersion != null && rebuilt.DeckVersion == null)
        {
            rebuilt.DeckVersion = slot.DeckVersion;
        }

        slot.ActiveInstance = rebuilt;
        Log.Info($"[SilksongMod] 【佩戴】槽位 {slot.Key} 原实例丢失，已按战斗初始化原型安全重建。");
        return rebuilt;
    }

    // ===== 事件驱动强制对账 =====

    /// <summary>
    /// 核心对账方法（带重入锁防递归）：确保全部期望【佩戴】槽位都有且仅有一个活跃实例位于手牌（或正在结算的 Play 牌堆）。
    /// </summary>
    public static async Task ReconcileWornCardsAsync(Player player)
    {
        if (player == null || player.Creature == null || player.Creature.IsDead)
        {
            return;
        }

        if (!LittleHornetRules.IsLittleHornetPlayer(player))
        {
            return;
        }

        ICombatState? combatState = player.Creature.CombatState;
        PlayerCombatState? pcs = player.PlayerCombatState;
        if (combatState == null || pcs == null || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        WornLedger ledger = Ledgers.GetValue(player, _ => new WornLedger());
        if (!ReferenceEquals(ledger.CombatState, combatState) || ledger.Slots.Count == 0)
        {
            InitializeCombatLedger(player);
            if (ledger.Slots.Count == 0)
            {
                return;
            }
        }

        if (ledger.Reconciling)
        {
            // 重入保护：记录仍需再次对账，由最外层循环收尾，避免递归死循环。
            ledger.ReconcileRequested = true;
            return;
        }

        ledger.Reconciling = true;
        try
        {
            for (int pass = 0; pass < MaxReconcilePasses; pass++)
            {
                if (player.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
                {
                    break;
                }

                ledger.ReconcileRequested = false;
                bool changed = await ReconcilePassAsync(player, ledger, pcs, combatState);
                if (!ledger.ReconcileRequested && !changed)
                {
                    break;
                }
            }
        }
        finally
        {
            ledger.Reconciling = false;
            ledger.ReconcileRequested = false;
        }
    }

    private static async Task<bool> ReconcilePassAsync(
        Player player,
        WornLedger ledger,
        PlayerCombatState pcs,
        ICombatState combatState)
    {
        bool changed = false;
        foreach (WornSlot slot in ledger.Slots)
        {
            if (player.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            List<CardModel> matches = CollectLiveMatches(pcs, player, slot);
            CardModel? active = ResolveActive(slot, matches);

            // 防重：同槽位多余实例（例如外部机制归还的旧牌未走拦截、或意外克隆副本）安全清理。
            foreach (CardModel extra in matches)
            {
                if (ReferenceEquals(extra, active))
                {
                    continue;
                }

                await DisposeDuplicateWornCardAsync(extra, slot);
                changed = true;
            }

            if (active == null)
            {
                active = RebuildInstance(combatState, player, slot);
                changed = true;
            }
            else
            {
                slot.ActiveInstance = active;
            }

            PileType? pileType = active.Pile?.Type;
            if (pileType == PileType.Hand || pileType == PileType.Play)
            {
                // 在手牌或正在打出结算：视为正常，跳过。
                continue;
            }

            // 缺失（Draw / Discard / Exhaust 或刚重建尚未入堆）：优先放置回手牌前先腾出 1 个位置。
            if (!await EnsureHandRoomForWornAsync(player, pcs))
            {
                // 全手牌皆为【佩戴】牌或无法挤出：安全中止本轮，防止死循环。
                break;
            }

            CardPileAddResult addResult = await CardPileCmd.Add(active, PileType.Hand, CardPilePosition.Bottom);
            changed = true;
            if (!addResult.success || active.Pile?.Type != PileType.Hand)
            {
                Log.Warn($"[SilksongMod] 【佩戴】槽位 {slot.Key} 回手失败（success={addResult.success}），本轮对账安全中止。");
                break;
            }
        }

        return changed;
    }

    private static List<CardModel> CollectLiveMatches(PlayerCombatState pcs, Player owner, WornSlot slot)
    {
        return pcs.AllCards
            .Where(card => card != null
                           && card.Owner == owner
                           && !card.HasBeenRemovedFromState
                           && card.Pile != null
                           && slot.Matches(card))
            .ToList();
    }

    private static CardModel? ResolveActive(WornSlot slot, List<CardModel> matches)
    {
        if (matches.Count == 0)
        {
            return null;
        }

        // 优先保留台账当前实例（且位于手牌/结算区）；其次手牌；再次结算区；再次原活跃实例；最后任意匹配。
        return matches.FirstOrDefault(card => ReferenceEquals(card, slot.ActiveInstance)
                                              && card.Pile?.Type is PileType.Hand or PileType.Play)
               ?? matches.FirstOrDefault(card => card.Pile?.Type == PileType.Hand)
               ?? matches.FirstOrDefault(card => card.Pile?.Type == PileType.Play)
               ?? matches.FirstOrDefault(card => ReferenceEquals(card, slot.ActiveInstance))
               ?? matches[0];
    }

    private static async Task DisposeDuplicateWornCardAsync(CardModel extra, WornSlot slot)
    {
        if (extra == null || extra.Pile == null || extra.HasBeenRemovedFromState)
        {
            return;
        }

        Log.Warn($"[SilksongMod] 检测到【佩戴】槽位 {slot.Key} 的重复副本 {extra.Id.Entry}，已清理多余实例。");
        try
        {
            await CardPileCmd.RemoveFromCombat(extra);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 清理【佩戴】重复副本时 RemoveFromCombat 失败，回退为直接移出状态：{ex.Message}");
            extra.RemoveFromState();
        }
    }

    /// <summary>
    /// 为即将回手的【佩戴】牌腾出 1 个手牌位置：若手牌已达有效上限（14），将手牌末尾最后获得的
    /// 非【佩戴】牌送回抽牌堆顶端；若全手牌皆【佩戴】牌则返回 false（安全中止，不移动任何牌）。
    /// </summary>
    public static async Task<bool> EnsureHandRoomForWornAsync(Player player, PlayerCombatState? pcs = null)
    {
        if (player == null)
        {
            return false;
        }

        pcs ??= player.PlayerCombatState;
        if (pcs == null)
        {
            return false;
        }

        int maxHand = LittleHornetRules.GetMaxHandSize(player);
        int guard = 0;
        while (pcs.Hand.Cards.Count >= maxHand)
        {
            if (++guard > 32)
            {
                return false;
            }

            CardModel? victim = null;
            for (int i = pcs.Hand.Cards.Count - 1; i >= 0; i--)
            {
                CardModel card = pcs.Hand.Cards[i];
                if (!IsWorn(card))
                {
                    victim = card;
                    break;
                }
            }

            if (victim == null)
            {
                // 全手牌皆为【佩戴】牌：安全中止。
                return false;
            }

            await CardPileCmd.Add(victim, PileType.Draw, CardPilePosition.Top);
        }

        return true;
    }

    // ===== 事件通知与防重查询 =====

    /// <summary>当【佩戴】牌进入 Hand / Play 时同步台账活跃实例（含 攻击 ↔ 冲刺攻击 变形同步映射）。</summary>
    public static void NotifyWornCardInActivePile(Player? player, CardModel? card)
    {
        if (player == null || card == null || !IsWorn(card) || card.Owner != player)
        {
            return;
        }

        if (!Ledgers.TryGetValue(player, out WornLedger? ledger) || ledger == null)
        {
            return;
        }

        ICombatState? combatState = player.Creature?.CombatState;
        if (combatState == null || !ReferenceEquals(ledger.CombatState, combatState))
        {
            return;
        }

        foreach (WornSlot slot in ledger.Slots)
        {
            if (slot.Matches(card))
            {
                slot.ActiveInstance = card;
                return;
            }
        }
    }

    /// <summary>
    /// 防重查询（供 CardPileCmd.Add 拦截使用）：若同逻辑槽位已存在另一个存活实例，
    /// 则阻止旧牌/外部副本被再次加入任何牌堆，避免后续外部机制归还旧牌时产生重复副本。
    /// </summary>
    public static bool ShouldSuppressDuplicateWornAdd(CardModel? card)
    {
        if (card == null || card.Owner == null || !IsWorn(card))
        {
            return false;
        }

        Player owner = card.Owner;
        if (!LittleHornetRules.IsLittleHornetPlayer(owner) || !CombatManager.Instance.IsInProgress)
        {
            return false;
        }

        if (!Ledgers.TryGetValue(owner, out WornLedger? ledger) || ledger == null)
        {
            return false;
        }

        ICombatState? combatState = owner.Creature?.CombatState;
        if (combatState == null || !ReferenceEquals(ledger.CombatState, combatState))
        {
            return false;
        }

        foreach (WornSlot slot in ledger.Slots)
        {
            if (!slot.Matches(card))
            {
                continue;
            }

            CardModel? active = slot.ActiveInstance;
            if (active != null
                && !ReferenceEquals(active, card)
                && !active.HasBeenRemovedFromState
                && active.Pile != null
                && active.Owner == owner)
            {
                return true;
            }

            return false;
        }

        return false;
    }

    /// <summary>测试/调试辅助：当前是否存在已初始化的战斗台账。</summary>
    public static bool HasActiveLedger(Player? player)
    {
        if (player == null || player.Creature == null)
        {
            return false;
        }

        return Ledgers.TryGetValue(player, out WornLedger? ledger)
               && ledger != null
               && ReferenceEquals(ledger.CombatState, player.Creature.CombatState)
               && ledger.Slots.Count > 0;
    }
}
