using System;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Relics;
using STS2RitsuLib;
using STS2RitsuLib.Combat.SecondaryResources;

namespace SilksongMod.Mechanics;

/// <summary>
/// 标记接口：卡牌在卡面左上角灵丝角标处显示「X」（消耗当前全部灵丝）而非固定数字（如编织者丝弹）。
/// 0 灵丝仍可打出，角标始终白色可支付态；对象池复用回普通耗丝牌时由 RitsuLib 正常覆写回数字。
/// </summary>
public interface IHornetVariableSilkCostCard
{
}

/// <summary>
/// 大黄蜂全局规则与「灵丝」副资源的统一入口。
/// 灵丝不再作为 Buff（Power）挂在血条下方，而是使用 RitsuLib 0.6.24 的次级战斗资源（SecondaryResource）框架：
/// - 独立于储君的辉星（Stars），状态按玩家附加在 PlayerCombatState 上，不读写 PlayerCombatState.Stars；
/// - 初始 0、名义上限 9（ClampToMaxAmount = true，任意写入都会按动态上限夹紧；收割者纹章激活时经上限钩子放宽至安全硬上限实现无限囤丝）；
/// - 默认无回合开始保底回丝（TurnStartPolicy.None）；
/// - 全量操作走 <see cref="SecondaryResourceCmd"/>，记录到 RitsuLib 战斗历史，联机确定性安全；
/// - 战斗 UI 计数器（<see cref="HornetSilkCounter"/>）与卡面第二费用角标（<see cref="NSecondaryResourceCardCostUi"/>）均由该定义驱动。
/// </summary>
public static class SilkResource
{
    /// <summary>模组内局部资源 ID；完整 ID 为 SILKSONG_MOD_SECONDARY_RESOURCE_SILK。</summary>
    public const string LocalId = "silk";

    /// <summary>灵丝基础上限（未计入丝轴延展器的动态加成）。</summary>
    public const int MaxSilk = 9;

    /// <summary>
    /// 灵丝硬上限（仅用于次级资源存储防溢出；实际可突破 9 上限，由【丝轴延展器】等上限钩子动态决定）。
    /// </summary>
    public const int MaxHardSilk = 999_999_999;

    /// <summary>每打出 1 张【织针攻击】卡牌获得的灵丝。</summary>
    public const int NeedleAttackSilkGain = 1;

    /// <summary>原版手牌上限（CardPile.MaxCardsInHand）。</summary>
    public const int VanillaMaxHandSize = 10;

    /// <summary>灵丝专属角标节点元标记：用于将其与第三方 RitsuLib 模组的 NSecondaryResourceCardCostUi 严格隔离。</summary>
    public const string SilkCostUiMetaKey = "silksong_mod_silk_cost_ui";

    /// <summary>卡面耗丝角标槽位：与储君星辉费用图标（StarIcon）相同的卡片左上角槽位。</summary>
    private static readonly Rect2 CardCostSlot = new(-186f, -189f, 58f, 58f);

    private const string VariableCostReadyHookMeta = "silksong_mod_variable_silk_cost_ready_hook";
    private const string VariableCostText = "X";

    // RitsuLib 0.114.0 NSecondaryResourceCardCostUi 内部缓存字段（反编译确认）：用于变量角标与对象池复用时不串台。
    private static readonly FieldInfo? CostUiLastTextField =
        typeof(NSecondaryResourceCardCostUi).GetField("_lastText", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? CostUiHasLastFontColorField =
        typeof(NSecondaryResourceCardCostUi).GetField("_hasLastFontColor", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? CostUiHasLastOutlineColorField =
        typeof(NSecondaryResourceCardCostUi).GetField("_hasLastOutlineColor", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? CostUiBoundCardField =
        typeof(NSecondaryResourceCardCostUi).GetField("_boundCard", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo? CostUiUpdateStateSubscriptionMethod =
        typeof(NSecondaryResourceCardCostUi).GetMethod("UpdateStateSubscription", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>
    /// 灵丝上限发生变化（如【寄生诅咒】进入/离开手牌导致 3 ↔ 9 动态切换）时触发，供灵丝计数器刷新「当前/上限」显示。
    /// 仅表现层通知，不参与任何战斗数值结算。
    /// </summary>
    public static event System.Action<Player>? MaxAmountChanged;

    /// <summary>通知指定玩家的灵丝计数器刷新上限显示（纯表现层）。</summary>
    public static void NotifyMaxAmountChanged(Player? player)
    {
        if (player != null)
        {
            MaxAmountChanged?.Invoke(player);
        }
    }

    /// <summary>已注册的灵丝副资源定义（须先调用 <see cref="Register"/>）。</summary>
    public static SecondaryResourceDefinition Definition { get; private set; } = null!;

    /// <summary>灵丝副资源的完整 ID（SILKSONG_MOD_SECONDARY_RESOURCE_SILK）。</summary>
    public static string Id => Definition.Id;

    /// <summary>
    /// 在模组初始化阶段注册灵丝副资源、常驻可见性（仅大黄蜂）与卡面耗丝角标 UI。
    /// 必须在内容包 Apply（卡牌构造并附带 SecondaryCosts）之前调用。
    /// </summary>
    public static void Register()
    {
        ModSecondaryResourceRegistry registry = RitsuLibFramework.GetSecondaryResourceRegistry(SilksongModInitializer.ModId);

        // 图标：优先模组目录，缺失时回退原版星辉图标占位
        string iconPath = SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.SilkResourceIcon(),
            SilksongAssetPaths.VanillaSilkResourceIconPlaceholder);

        Definition = registry.Register(LocalId, new SecondaryResourceDefinition(
            defaultAmount: 0,
            baseMaxAmount: MaxSilk,
            minAmount: 0,
            hardMaxAmount: MaxHardSilk,
            turnStartPolicy: SecondaryResourceTurnStartPolicy.None,
            persistencePolicy: SecondaryResourcePersistencePolicy.Combat,
            smallIconPath: iconPath,
            largeIconPath: iconPath)
        {
            ClampToMaxAmount = true,
        });

        // 即使当前灵丝为 0，也始终在大黄蜂的战斗界面显示灵丝计数器
        registry.AlwaysShowInCombatUiForCharacter<Hornet>(LocalId);

        RegisterCardCostUi(registry);
    }

    /// <summary>
    /// 卡面第二费用角标：参照储君星辉费用（StarIcon）的位置，在卡牌左上角显示「灵丝图标 + 耗丝数字」。
    /// 只有带有灵丝费用的卡牌（如缚丝、耗丝重击）会显示该角标。
    /// </summary>
    private static void RegisterCardCostUi(ModSecondaryResourceRegistry registry)
    {
        var style = new SecondaryResourceCardCostUiStyle
        {
            SlotSize = new Vector2(58f, 58f),
            IconSize = new Vector2(50f, 50f),
            FontSize = 26,
            OutlineSize = 12,
            LabelOffset = Vector2.Zero,
            AffordableColor = HornetEnergyCounter.ActiveEnergyFontColor,
            AffordableOutlineColor = HornetEnergyCounter.ActiveEnergyOutlineColor,
            UnaffordableColor = HornetEnergyCounter.ZeroEnergyFontColor,
            UnaffordableOutlineColor = HornetEnergyCounter.ZeroEnergyOutlineColor,
            ReserveVanillaStarCostSlot = true,
        };

        registry.RegisterCardUi<NCard, NSecondaryResourceCardCostUi>(
            "silk_card_cost",
            _ =>
            {
                NSecondaryResourceCardCostUi ui = NSecondaryResourceCardCostUi.Create(Definition, style);
                ui.SetMeta(SilkCostUiMetaKey, true);
                // 与 card.tscn 中 StarIcon 相同的锚点与偏移，渲染在 CardContainer（NCard.Body）左上角
                ui.SetAnchorsPreset(Control.LayoutPreset.Center);
                ui.AnchorLeft = 0.5f;
                ui.AnchorTop = 0.5f;
                ui.AnchorRight = 0.5f;
                ui.AnchorBottom = 0.5f;
                ui.OffsetLeft = CardCostSlot.Position.X;
                ui.OffsetTop = CardCostSlot.Position.Y;
                ui.OffsetRight = CardCostSlot.End.X;
                ui.OffsetBottom = CardCostSlot.End.Y;
                ui.GrowHorizontal = Control.GrowDirection.Both;
                ui.GrowVertical = Control.GrowDirection.Both;
                return ui;
            },
            ctx =>
            {
                try
                {
                    if (!CardOrPlanHasSilkCost(ctx.Card, ctx.Plan))
                    {
                        if (ctx.Node.Visible)
                        {
                            ctx.Node.Visible = false;
                        }

                        return;
                    }

                    if (ctx.Card is IHornetVariableSilkCostCard)
                    {
                        ApplyVariableSilkCostUi(ctx.Node, ctx.Parent as NCard);
                        return;
                    }

                    // 固定耗丝牌在【借我点丝】免耗期间强制显示绿色「0」，不依赖 RitsuLib 对 0 费行的展示策略。
                    // 不可变 Canonical 模板不读取 Owner（避免图鉴/预览阶段触发 CanonicalModelException）。
                    if (ctx.Card != null
                        && ctx.Card.IsMutable
                        && ctx.Card.Owner != null
                        && HornetFreeSilkPower.IsActiveFor(ctx.Card.Owner.Creature))
                    {
                        ApplyFreeSilkCostUi(ctx.Node, ctx.Parent as NCard);
                        return;
                    }

                    // 普通耗丝牌：恢复自动刷新绑定并交由 RitsuLib 正常刷新数字/颜色/可见性。
                    ctx.Node.AutoRefresh = true;
                    ctx.Node.Refresh(ctx);
                }
                catch (ObjectDisposedException)
                {
                    // 卡牌节点正在销毁/回池时忽略。
                }
            });
    }

    /// <summary>
    /// 将变量耗丝卡（如编织者丝弹）的灵丝角标刷新为「X」：可见、置顶、白色可支付字色，
    /// 同时解除 RitsuLib 对旧卡牌的自动刷新订阅并清空其文本/颜色缓存，确保对象池复用不串台。
    /// </summary>
    internal static void ApplyVariableSilkCostUi(NSecondaryResourceCardCostUi? costUi, NCard? ownerCard)
    {
        ApplyManualSilkCostUi(costUi, ownerCard, VariableCostText);
    }

    /// <summary>【借我点丝】免耗期间：固定耗丝牌角标手动显示绿色「0」（可支付态）。</summary>
    internal static void ApplyFreeSilkCostUi(NSecondaryResourceCardCostUi? costUi, NCard? ownerCard)
    {
        ApplyManualSilkCostUi(costUi, ownerCard, "0");
    }

    private static void ApplyManualSilkCostUi(NSecondaryResourceCardCostUi? costUi, NCard? ownerCard, string text)
    {
        if (costUi == null || !GodotObject.IsInstanceValid(costUi))
        {
            return;
        }

        costUi.AutoRefresh = false;
        ClearRitsuCostUiBinding(costUi);

        if (!costUi.IsNodeReady() && !costUi.HasMeta(VariableCostReadyHookMeta))
        {
            costUi.SetMeta(VariableCostReadyHookMeta, true);
            costUi.Ready += () =>
            {
                if (string.Equals(text, VariableCostText, StringComparison.Ordinal))
                {
                    ApplyVariableSilkCostUi(costUi, ownerCard);
                }
                else
                {
                    ApplyFreeSilkCostUi(costUi, ownerCard);
                }
            };
        }

        if (!costUi.Visible)
        {
            costUi.Visible = true;
        }

        ApplySilkCostUiLayerOrder(costUi);

        MegaLabel? label = FindCostUiMegaLabel(costUi);
        if (label != null)
        {
            if (!string.Equals(label.Text, text, StringComparison.Ordinal))
            {
                label.SetTextAutoSize(text);
            }

            Color fontColor = HornetEnergyCounter.ActiveEnergyFontColor;
            if (label.GetThemeColor(ThemeConstants.Label.FontColor, "Label") != fontColor)
            {
                label.AddThemeColorOverride(ThemeConstants.Label.FontColor, fontColor);
            }

            Color outlineColor = HornetEnergyCounter.ActiveEnergyOutlineColor;
            if (label.GetThemeColor(ThemeConstants.Label.FontOutlineColor, "Label") != outlineColor)
            {
                label.AddThemeColorOverride(ThemeConstants.Label.FontOutlineColor, outlineColor);
            }
        }

        // 清空 RitsuLib 缓存：之后复用到普通耗丝牌时必定重新写入数字并重设颜色。
        try
        {
            CostUiLastTextField?.SetValue(costUi, null);
            CostUiHasLastFontColorField?.SetValue(costUi, false);
            CostUiHasLastOutlineColorField?.SetValue(costUi, false);
        }
        catch (Exception)
        {
            // 反射缓存同步失败不影响角标显示。
        }

        if (ownerCard != null && GodotObject.IsInstanceValid(ownerCard))
        {
            SecondaryResourceCardUiLayout.ReserveVanillaStarCostSlot(ownerCard);
        }
    }

    /// <summary>
    /// 灵丝费用角标层级修正：显式归入 ZIndex 0 的相对层级，
    /// 并通过父节点子节点末尾排序保证绘制在本卡卡图与卡框之上，
    /// 同时绝不穿透遮挡其他卡牌或 HoverTip 悬停提示框。
    /// </summary>
    internal static void ApplySilkCostUiLayerOrder(NSecondaryResourceCardCostUi? costUi)
    {
        if (costUi == null || !GodotObject.IsInstanceValid(costUi))
        {
            return;
        }

        costUi.ZIndex = 0;
        costUi.ZAsRelative = true;
        Node? parent = costUi.GetParent();
        if (parent != null && costUi.GetIndex() != parent.GetChildCount() - 1)
        {
            parent.MoveChild(costUi, parent.GetChildCount() - 1);
        }
    }

    private static void ClearRitsuCostUiBinding(NSecondaryResourceCardCostUi costUi)
    {
        try
        {
            CostUiBoundCardField?.SetValue(costUi, null);
            CostUiUpdateStateSubscriptionMethod?.Invoke(costUi, null);
        }
        catch (Exception)
        {
            // 解除旧绑定失败时保持角标显示即可。
        }
    }

    private static MegaLabel? FindCostUiMegaLabel(Node parent)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            return null;
        }

        for (int i = parent.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = parent.GetChild(i);
            if (child is MegaLabel label && GodotObject.IsInstanceValid(label))
            {
                return label;
            }

            MegaLabel? nested = FindCostUiMegaLabel(child);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>
    /// 判断卡牌是否真正附带灵丝费用（不创建新的费用集合）；供卡面角标与 NCard 渲染补丁共用。
    /// </summary>
    public static bool CardHasSilkCost(CardModel? card)
    {
        if (card == null)
        {
            return false;
        }

        if (card is IHornetVariableSilkCostCard)
        {
            return true;
        }

        try
        {
            if (SecondaryResourceCardExtensions.TryGetSecondaryCosts(card, out SecondaryResourceCostSet? costs)
                && costs != null)
            {
                foreach (string resourceId in costs.ResourceIds)
                {
                    if (string.Equals(resourceId, Id, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // 卡牌节点正在销毁时忽略。
        }

        return false;
    }

    private static bool CardOrPlanHasSilkCost(CardModel? card, SecondaryResourcePaymentPlan? plan)
    {
        if (CardHasSilkCost(card))
        {
            return true;
        }

        if (plan == null)
        {
            return false;
        }

        foreach (SecondaryResourcePaymentLine line in plan.Lines)
        {
            if (string.Equals(line.ResourceId, Id, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>读取玩家当前灵丝数量（无战斗状态时返回 0）。</summary>
    public static int GetSilk(Player? player)
    {
        return player != null && ModSecondaryResourceRegistry.HasAny
            ? SecondaryResourceCmd.Get(player, Id)
            : 0;
    }

    /// <summary>收割者纹章激活时灵丝无实际上限（UI 显示 ∞）。</summary>
    public static bool IsUnlimitedMax(Player? player)
    {
        return SilksongModSettings.HighCeilingMode
               && HornetCrestRules.GetActiveCrest(player) is HornetReaperCrest
               && !HornetParasiteCurse.IsInHand(player);
    }

    /// <summary>读取玩家当前灵丝上限（经钩子修正并夹紧后的值，默认 9；收割者激活时为安全硬上限）。</summary>
    public static int GetMaxSilk(Player? player)
    {
        if (player == null || !ModSecondaryResourceRegistry.HasAny)
        {
            return MaxSilk;
        }

        return SecondaryResourceCmd.GetMax(player, Id) ?? MaxSilk;
    }

    /// <summary>灵丝消耗校验接口：当前灵丝是否足够支付 amount。</summary>
    public static bool CanSpendSilk(Player? player, int amount)
    {
        return player != null && amount >= 0 && GetSilk(player) >= amount;
    }

    /// <summary>
    /// 增加灵丝（受动态上限约束，不会溢出；上限可被【丝轴延展器】累加）。
    /// 计算实际溢出量 <c>overflow = max(0, before + gained - max)</c>，转发给【丝轴延展器】转化抽牌
    /// （每溢出 2 点抽 1 张，余数保留）。返回操作后的灵丝数量。
    /// </summary>
    public static async Task<int> GainSilk(Player player, int amount, AbstractModel? source = null)
    {
        if (amount <= 0 || ModSecondaryResourceRegistry.HasAny == false)
        {
            return GetSilk(player);
        }

        int before = GetSilk(player);
        int max = GetMaxSilk(player);
        int after = await SecondaryResourceCmd.Gain(player, Id, amount, source);

        int overflow = (int)System.Math.Max(0L, (long)before + amount - max);
        if (overflow > 0)
        {
            await HornetSpoolExtenderPower.OnSilkOverflowAsync(player, overflow, source);
        }

        return after;
    }

    /// <summary>
    /// 将灵丝清零重置（每场战斗结束/开始时调用；资源默认值即为 0）。
    /// </summary>
    public static void ResetSilk(Player? player, AbstractModel? source = null)
    {
        if (player == null || !ModSecondaryResourceRegistry.HasAny || player.PlayerCombatState == null)
        {
            return;
        }

        try
        {
            SecondaryResourceCmd.Reset(player, Id, toMax: false, source);
        }
        catch (System.Exception)
        {
            // 战斗清理阶段资源可能已随战斗状态销毁：安全忽略，不影响流程。
        }
    }

    /// <summary>消耗灵丝；不足时返回 false 且不扣除。</summary>
    public static Task<bool> SpendSilk(Player player, int amount, CardModel? card = null, AbstractModel? source = null)
    {
        if (amount <= 0)
        {
            return Task.FromResult(true);
        }

        return ModSecondaryResourceRegistry.HasAny
            ? SecondaryResourceCmd.Spend(player, Id, amount, card, source)
            : Task.FromResult(false);
    }

    /// <summary>
    /// 纯表现层：刷新本地玩家手牌中所有卡牌的显示预览（灵丝费用角标、能量费用、临时【消耗】关键词等），
    /// 供【借我点丝】免耗灵丝与【虚空浪潮】手牌修饰器生效/清除时同步刷新；不改变任何战斗数值。
    /// </summary>
    public static void RefreshHandCardPreviews(Player? player)
    {
        if (player == null
            || !LocalContext.IsMe(player)
            || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        Player targetPlayer = player;
        CardPile? hand = CardPile.Get(PileType.Hand, targetPlayer);
        if (hand == null)
        {
            return;
        }

        for (int i = 0; i < hand.Cards.Count; i++)
        {
            CardModel? card = hand.Cards[i];
            if (card == null || !card.IsMutable || !ReferenceEquals(card.Owner, targetPlayer))
            {
                continue;
            }

            NCard? node = NCard.FindOnTable(card, PileType.Hand);
            if (node != null && GodotObject.IsInstanceValid(node))
            {
                node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            }
        }
    }

    /// <summary>
    /// 创建灵丝副资源悬停提示：
    /// - 战斗内且能读取到当前大黄蜂玩家：按实时 CurrentSilk / MaxSilk 动态生成（本地化键 .description）；
    /// - 非战斗 / 无实时玩家（卡牌图鉴、奖励预览等）：仅显示上限与获取/消耗/重置规则（本地化键 .rules），
    ///   绝不显示过时的「当前灵丝：0 / 9」。
    /// </summary>
    public static HoverTip CreateHoverTip(Player? player = null)
    {
        if (player != null && CombatManager.Instance.IsInProgress)
        {
            if (IsUnlimitedMax(player))
            {
                // 收割者无限上限：RitsuLib 在 maxAmount = null 时不会替换 {MaxAmount}，
                // 改用手动本地化键 .unlimited_description 填充当前灵丝 {Amount}。
                LocString unlimitedTitle = new(Definition.EffectiveLocTable, Definition.EffectiveTitleKey);
                LocString unlimitedDesc = new(Definition.EffectiveLocTable, $"{Id}.unlimited_description");
                unlimitedDesc.Add("Amount", GetSilk(player));
                return new HoverTip(unlimitedTitle, unlimitedDesc, LoadSmallIcon());
            }

            return ModSecondaryResourceRegistry.CreateHoverTip(
                Id,
                GetSilk(player),
                GetMaxSilk(player));
        }

        LocString title = new(Definition.EffectiveLocTable, Definition.EffectiveTitleKey);
        LocString rules = new(Definition.EffectiveLocTable, $"{Id}.rules");
        return new HoverTip(title, rules, LoadSmallIcon());
    }

    private static Texture2D? LoadSmallIcon()
    {
        if (string.IsNullOrEmpty(Definition.SmallIconPath))
        {
            return null;
        }

        try
        {
            return ResourceLoader.Load<Texture2D>(Definition.SmallIconPath);
        }
        catch
        {
            return null;
        }
    }
}
