using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 野兽纹章专属 `[野兽]缚丝`：0 费 / 4 丝（重写 <see cref="HornetCrestBindCard.BindSilkCost"/>），技能，锁定不可删/变/入白槽；
/// 完全替换基础缚丝的格挡与回血：不获得格挡、不直接回血、不计入缚丝回血配额；
/// 改为施加 <see cref="HornetBeastBindPower"/>：本回合每次打出攻击牌回复 3(4) 点生命（不限次数），
/// 且【织针】攻击与【蓄力斩】伤害 ×1.25、对拥有格挡的目标伤害翻倍；
/// 同时开启【血债血偿】：能量不足时可消耗生命代替能量打出任意牌（每缺 1 费扣 3 点生命）。
/// </summary>
public sealed class HornetBeastBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HornetHoverTips.ChargeSlash(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    private const string HealPerHitVarName = "HealPerHit";

    public HornetBeastBind()
        : base("silksong_mod_card_hornet_beast_bind")
    {
    }

    protected override int BindSilkCost => 4;

    public override bool GainsBlock => false;

    protected override bool UsesStandardBindCore => false;

    protected override bool UsesStandardBindHealQuota => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(HealPerHitVarName, 3m)
    ];

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        int healPerHit = System.Math.Max(1, base.DynamicVars[HealPerHitVarName].IntValue);
        await HornetBeastBindPower.ApplyBeastBindAsync(
            choiceContext,
            base.Owner.Creature,
            healPerHit,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[HealPerHitVarName].UpgradeValueBy(1m);
    }
}
