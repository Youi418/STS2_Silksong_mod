using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「直针」：普通，0 费 / 弹药 3(4)，攻击 / 单体；
/// 造成 4(6) 点伤害，施加 1 层【易伤】。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS = 0.20s 交替播放）→ 第 2 帧 0.05s 离手瞬间播 throw_effect +
/// tool_straight_pin.ogg → pin_fly（20 FPS，1.2×，白色速度线拖尾）高速直线飞行 0.22s →
/// pin_thunk（20 FPS，0.20s）+ 微震停顿 0.15s 后淡出；等 0.27s（0.05s + 0.22s）原子结算伤害并施加易伤。
/// </summary>
public sealed class HornetStraightPin : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromPower<VulnerablePower>());

    private const string AssetEntry = "silksong_mod_card_hornet_straight_pin";
    private const decimal VulnerableAmount = 1m;

    public HornetStraightPin()
        : base(0, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(4m, ValueProp.Move)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            NextRegularToolThrowAnimName(),
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowFps);

        Vector2? originOpt = GetToolCastOrigin(base.Owner.Creature);
        Vector2? targetOpt = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        // ToolThrow Q 第 2 帧（0.050s）出手：播 throw_effect + 投掷音效并释放高速直针（飞行 0.22s）。
        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolStraightPinSfx);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolPinProjectile(originOpt.Value, targetOpt.Value, travelDuration: 0.22f, scale: 1.2f);
        }

        // 等飞行 0.22s 抵达目标（总计 0.27s）后原子结算。
        await WaitToolTimingAsync(0.22f);

        await ExecuteRedToolAttackAsync(this, choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue);

        Creature? target = cardPlay.Target;
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<VulnerablePower>(
            choiceContext,
            target,
            VulnerableAmount,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
    }
}
