using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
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
/// 红色工具「机轮刃」：罕见，1 费 / 弹药 2(3)，攻击 / 全体；
/// 对随机存活敌人造成 2(3) 点伤害 7 次，每次命中使用确定性 RNG
/// <c>RunState.Rng.CombatTargets.NextItem</c> 实时选取存活敌人；每次命中目标后立即对其施加 1 层原版【虚弱】。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect → 大黄蜂前方播
/// Wheel_Unfold（16 帧 @50 FPS = 0.32s，原版真实展开速度！）→ 展开完毕瞬间播 tool_cogwork_saw.ogg 并启动
/// Wheel_Spin（15 FPS，1.30×）冲入敌阵碾压 0.42s，沿途持续喷射 Wheel_Sparks（20 FPS）；
/// 同步按 0.06s 节奏错峰结算 7 段随机伤害。
/// </summary>
public sealed class HornetCogworkSaw : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromPower<WeakPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_cogwork_saw";
    private const int HitCount = 7;
    private const decimal BaseDamage = 2m;
    private const float WheelTravelDuration = 0.42f;
    private const float WheelUnfoldDuration = 0.32f;
    private const float HitRhythm = 0.06f;
    private static readonly Vector2 UnfoldPointOffset = new(125f, 4f);

    public HornetCogworkSaw()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new RepeatVar(HitCount)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner == null || combatState == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            NextRegularToolThrowAnimName(),
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowFps);

        decimal damage = base.DynamicVars.Damage.BaseValue;
        int repeats = base.DynamicVars.Repeat.IntValue;

        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        Vector2? unfoldOpt = GetToolFrontPoint(owner.Creature, UnfoldPointOffset) ?? originOpt;
        Vector2? enemyCenterOpt = HornetCombatVfx.GetEnemySideCenter(combatState);
        if (!enemyCenterOpt.HasValue)
        {
            List<Creature> initialAlive = SnapshotAliveEnemies(combatState);
            if (initialAlive.Count > 0)
            {
                enemyCenterOpt = HornetCombatVfx.GetCreatureCenter(initialAlive[0]);
            }
        }

        // 0.05s 离手帧播 throw_effect，随后在前方播放原版 50 FPS Wheel_Unfold 展开（0.32s）。
        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        if (unfoldOpt.HasValue)
        {
            HornetCombatVfx.PlayToolWheelUnfold(unfoldOpt.Value, duration: WheelUnfoldDuration, scale: 1.25f);
        }

        // 展开完毕瞬间（+0.32s）进入碾压并播 tool_cogwork_saw.ogg。
        await WaitToolTimingAsync(WheelUnfoldDuration);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCogworkSawSfx);
        if (unfoldOpt.HasValue && enemyCenterOpt.HasValue)
        {
            HornetCombatVfx.PlayToolCogworkWheel(
                unfoldOpt.Value,
                enemyCenterOpt.Value,
                duration: WheelTravelDuration,
                scale: 1.30f);
        }

        // 确定性随机（联机同步安全）：按 0.06s 节奏逐段结算 7 次随机伤害（总计 0.42s）。
        var rng = owner.RunState.Rng.CombatTargets;
        for (int i = 0; i < repeats; i++)
        {
            List<Creature> alive = SnapshotAliveEnemies(combatState);
            if (alive.Count == 0)
            {
                break;
            }

            Creature? target = rng.NextItem(alive);
            if (target != null && !target.IsDead)
            {
                await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);
                if (!target.IsDead && target.CanReceivePowers && !owner.Creature.IsDead)
                {
                    await PowerCmd.Apply<WeakPower>(choiceContext, target, 1m, owner.Creature, this);
                }
            }

            await WaitToolTimingAsync(HitRhythm);
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
    }
}
