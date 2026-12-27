using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「三重镖」：普通，1 费 / 弹药 3(4)，攻击 / 随机敌人；
/// 造成 4(6) 点伤害 3 次（每次独立用确定性 RNG 随机选取存活敌人），
/// 每命中 1 名不同的敌人（结算伤害后、按本次出牌 HashSet 去重）立即获得 1 点灵丝。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect + tool_tripin.ogg →
/// 按 tool_attacks.json [TriPin Ground R] 以 0° / +10° / +20° 扇形同时高速齐发 3 枚 tripin_fly
/// （20 FPS，1.2×，白色速度线拖尾，约 0.22s）→ 3 处播 tripin_thunk（20 FPS，0.25s）+ 停顿 0.15s；
/// 等 0.27s 后原子结算 3 段伤害。
/// </summary>
public sealed class HornetThreefoldPin : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null));

    private const string AssetEntry = "silksong_mod_card_hornet_threefold_pin";
    private const int HitCount = 3;

    public HornetThreefoldPin()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.RandomEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(4m, ValueProp.Move),
        new RepeatVar(HitCount)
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
        if (!targetOpt.HasValue)
        {
            List<Creature> initialAlive = SnapshotAliveEnemies(base.CombatState);
            if (initialAlive.Count > 0)
            {
                targetOpt = HornetCombatVfx.GetCreatureCenter(initialAlive[0]);
            }
        }

        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolTripinSfx);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolTriPinFan(originOpt.Value, targetOpt.Value, travelDuration: 0.22f, scale: 1.2f);
        }

        // 等飞行 0.22s 抵达目标（总计 0.27s）后，按确定性 RNG 逐段随机选敌结算并回丝。
        await WaitToolTimingAsync(0.22f);

        decimal damage = base.DynamicVars.Damage.BaseValue;
        int repeats = base.DynamicVars.Repeat.IntValue;
        HashSet<Creature> hitEnemies = [];
        for (int i = 0; i < repeats; i++)
        {
            if (base.Owner == null || base.Owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            List<Creature> alive = SnapshotAliveEnemies(base.CombatState);
            if (alive.Count == 0)
            {
                break;
            }

            Creature? target = base.Owner.RunState.Rng.CombatTargets.NextItem(alive);
            if (target == null || target.IsDead)
            {
                continue;
            }

            await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);

            // 仅本次出牌首次命中该敌人时产 1 丝（3 次全中同一敌人最多 +1 丝）。
            if (hitEnemies.Add(target) && base.Owner != null && !base.Owner.Creature.IsDead)
            {
                await SilkResource.GainSilk(base.Owner, 1, this);
            }
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
    }
}
