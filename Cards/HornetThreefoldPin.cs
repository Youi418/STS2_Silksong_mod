using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「三重镖」：普通，1 费 / 弹药 3(4)，攻击 / 单体；
/// 造成 3(4) 点伤害 3 次。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect + tool_tripin.ogg →
/// 按 tool_attacks.json [TriPin Ground R] 以 0° / +10° / +20° 扇形同时高速齐发 3 枚 tripin_fly
/// （20 FPS，1.2×，白色速度线拖尾，约 0.22s）→ 3 处播 tripin_thunk（20 FPS，0.25s）+ 停顿 0.15s；
/// 等 0.27s 后原子结算 3 段伤害。
/// </summary>
public sealed class HornetThreefoldPin : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_threefold_pin";
    private const int HitCount = 3;

    public HornetThreefoldPin()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(3m, ValueProp.Move),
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

        // 等飞行 0.22s 抵达目标（总计 0.27s）后原子结算 3 段。
        await WaitToolTimingAsync(0.22f);

        await ExecuteRedToolAttackAsync(this, choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue, hitCount: HitCount);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
    }
}
