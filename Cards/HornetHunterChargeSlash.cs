using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章「蓄力斩」形态：3 费，攻击，保留，无【织针】标签；
/// 对单个敌人造成 9(12) 点伤害 2 次（hunter_attack 突刺动作 + 前冲归位 + hunter_attack_vfx），
/// 随后独立产丝 +2 点；通过猎手纹章 <see cref="Relics.HornetHunterCrest.ChargeAttackCardType"/> 接入猎手【专注】乘区与跨纹章切换继承。
/// </summary>
public sealed class HornetHunterChargeSlash : HornetCrestChargeSlashCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_hunter_charge_slash";
    private const string SilkVar = "Silk";
    private const string RepeatVarName = "Repeat";

    public HornetHunterChargeSlash()
        : base(AssetEntry)
    {
    }

    /// <summary>唯一进入常规卡池的蓄力斩代表形态（池权重严格 1×），其余 7 张纹章形态仅由切纹章/展示对齐生成。</summary>
    public override bool IsPoolRepresentative => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(9m, ValueProp.Move),
        new RepeatVar(2),
        new DynamicVar(SilkVar, 2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int hits = Math.Max(1, base.DynamicVars[RepeatVarName].IntValue);
        await HornetCrestAttackCard.ExecuteHunterAttackAsync(
            this,
            choiceContext,
            cardPlay,
            base.DynamicVars.Damage.BaseValue,
            hits);

        if (base.Owner == null)
        {
            return;
        }

        // 独立产丝 +2 点（不依赖【织针】词条，不触发猎手专注叠层与疾风步）。
        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
