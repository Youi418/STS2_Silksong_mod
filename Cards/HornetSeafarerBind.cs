using System.Collections.Generic;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 远航者纹章专属 `[远航者]缚丝`：0 费 / 6 丝，技能，锁定不可删/变/入白槽；
/// 覆写 <see cref="HornetCrestBindCard.BaseBindExecutionCount"/> = 3，单次出牌连续发动 3 段标准缚丝
/// （携带多重缚丝器时执行 4 段，整张牌仅消耗 1 次回血配额）：
/// 每段获得 4 点格挡并回复 2(3) 点生命；配额耗尽时每段回血量转为等量额外格挡（每段共 6(7) 格挡）。
/// 每段均触发纹章专属与执行级联动（爪镜 / 锯齿环），出牌级联动（护佑钟 / 注丝套针）整张牌仅触发 1 次。
/// </summary>
public sealed class HornetSeafarerBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    private const int SeafarerBindSilkCost = 6;
    private const int SeafarerBindExecutionCount = 3;
    private const decimal SeafarerBindBlock = 4m;
    private const decimal SeafarerBindHeal = 2m;
    private const decimal SeafarerBindUpgradeHeal = 1m;

    public HornetSeafarerBind()
        : base("silksong_mod_card_hornet_seafarer_bind")
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override int BindSilkCost => SeafarerBindSilkCost;

    protected override int BaseBindExecutionCount => SeafarerBindExecutionCount;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(SeafarerBindBlock, ValueProp.Move),
        new HealVar(SeafarerBindHeal)
    ];

    protected override void OnUpgrade()
    {
        // 升级仅提高每段回复量 2 → 3；每段基础格挡保持 4（超额转盾时每段为 7）。
        base.DynamicVars.Heal.UpgradeValueBy(SeafarerBindUpgradeHeal);
    }
}
