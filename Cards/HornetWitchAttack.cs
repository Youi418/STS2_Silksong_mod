using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using SilksongMod.Powers;

using MegaCrit.Sts2.Core.HoverTips;
using System.Collections.Generic;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 女巫纹章专属 `[女巫]攻击`：1 费，攻击，带【织针】，造成 5(8) 点伤害并产 1 丝；
/// 专属演出：0.08s 前冲到位后播放 8 帧甩藤大幅横扫（22 FPS）+ 敌人身上 1.40× 提亮青灰藤弧刀光
/// + crest_witch_slash.ogg；
/// 攻击结算后，若主目标仍存活且可接受 Power，额外对主目标施加 1 层 <see cref="HornetTwistedRootsPower"/>
/// （配合女巫纹章常驻被动，主目标共吃 2 层、其余存活敌人各 1 层）。
/// </summary>
public sealed class HornetWitchAttack : HornetCrestAttackCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetTwistedRootsPower>());

    private const decimal ExtraRootsOnTarget = 1m;
    private static readonly Color WitchVfxTint = new(1.25f, 1.25f, 1.25f, 1f);

    public HornetWitchAttack()
        : base("silksong_mod_card_hornet_witch_attack")
    {
    }

    protected override string SlashAnimName => "crest_witch_slash";

    protected override string? SlashVfxName => "crest_witch_slash_vfx";

    protected override float SlashBodyFps => 22f;

    protected override float SlashVfxFps => 13f;

    protected override float SlashVfxScale => 1.40f;

    protected override Color? SlashVfxTint => WitchVfxTint;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestWitchSlashSfx;

    protected override decimal BaseDamage => 5m;

    protected override decimal UpgradeDamage => 3m;

    protected override int HitCount => 1;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await base.OnPlay(choiceContext, cardPlay);

        if (base.Owner == null || cardPlay?.Target == null)
        {
            return;
        }

        Creature target = cardPlay.Target;
        if (target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<HornetTwistedRootsPower>(
            choiceContext,
            target,
            ExtraRootsOnTarget,
            base.Owner.Creature,
            this);
    }
}
