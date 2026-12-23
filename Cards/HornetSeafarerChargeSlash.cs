using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 远航者纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，保留降费 1 次，无【织针】，带【强制真实伤害】关键词；
/// 对单个敌人造成 18(25) 点强制真实伤害（经 <see cref="HornetTrueDamageRules"/> 结算：无视格挡/减伤/无形/锁血）并独立产丝 +1。
/// </summary>
public sealed class HornetSeafarerChargeSlash : HornetCrestChargeSlashCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_seafarer_charge_slash";
    private const string SilkVar = "Silk";

    public HornetSeafarerChargeSlash()
        : base(AssetEntry)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Retain,
        SilkKeywords.ForcedTrueDamageKeyword
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(18m, HornetTrueDamageRules.ForcedTrueDamageProps),
        new DynamicVar(SilkVar, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await HornetCrestAttackCard.ExecuteHunterAttackAsync(
            this,
            choiceContext,
            cardPlay,
            base.DynamicVars.Damage.BaseValue,
            forcedTrueDamage: true);

        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(7m);
    }
}
