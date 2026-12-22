using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）纹章专属 `[纹章]攻击` 抽象基类：
/// - 1 费、攻击、基础稀有度、带【织针】关键词（每打出 1 张获得 1 点灵丝，由织者纺锤统一结算）；
/// - 基础伤害 6(9)（标准可升级）；
/// - 出牌时播放战斗动作 "hunter_attack" + 刀光特效 "hunter_attack_vfx" + 音效 hunter_attack.ogg；
///   自定义刀光序列帧缺失时自动回退原版 vfx/vfx_attack_slash。
/// </summary>
public abstract class HornetCrestAttackCard : ModCardTemplate
{
    public const string AttackAnimName = "hunter_attack";
    public const string AttackVfxName = "hunter_attack_vfx";

    private readonly string _assetEntry;

    protected HornetCrestAttackCard(string assetEntry)
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
        _assetEntry = assetEntry;
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.NeedleKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.Owner)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(6m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner?.Creature,
            AttackAnimName,
            AttackVfxName,
            SilksongAssetPaths.HunterAttackSfx);

        var attack = DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target);

        if (!HornetCreatureVisuals.HasVfxFrames(AttackVfxName))
        {
            // 自定义刀光特效缺失时回退原版斩击命中特效。
            attack = attack.WithHitFx("vfx/vfx_attack_slash");
        }

        await attack.Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
