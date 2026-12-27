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
using SilksongMod.Powers;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「蜇刺碎片」：普通，0 费 / 弹药 3(4)，技能 / 自身；
/// 施加 <see cref="HornetStingShardPower"/>（空中锋刺）：回合结束时若场上有敌人意图攻击，
/// 在敌方出手前反击所有意图攻击的敌人各造成 6(9) 点伤害并施加 1 层【虚弱】；否则对全体敌人造成 6(9) 点伤害，
/// 随后移除本 Power（多张叠加累加伤害）。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect + tool_barb_throw.ogg →
/// 按 ThrowVelocity=(33,17) 斜上抛 barb_fly（15 FPS，0.60×）0.27s 至前方半空 →
/// 完整播放 barb_set（14 帧 @15 FPS = 0.93s）后柔和淡出；回合末触发时由 Power 播放 tool_barb_burst.ogg +
/// barb_burst（12 帧 @15 FPS = 0.80s）与 6 枚 barb_splinter_fly 四散飞刺。
/// </summary>
public sealed class HornetStingShard : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromPower<HornetStingShardPower>(),
            HoverTipFactory.FromPower<WeakPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_sting_shard";

    private static readonly Vector2 FieldPointOffset = new(220f, -18f);

    public HornetStingShard()
        : base(0, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(6m, ValueProp.Unpowered)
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
        Vector2? fieldOpt = GetToolFrontPoint(base.Owner.Creature, FieldPointOffset);

        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolBarbThrowSfx);
        if (originOpt.HasValue && fieldOpt.HasValue)
        {
            HornetCombatVfx.PlayToolBarbThrow(originOpt.Value, fieldOpt.Value, duration: 0.27f, scale: 0.60f);
        }

        // 等飞行 0.27s 抵达前方半空（总计 0.32s）后上 Power；barb_set 展开留在场上完整播放。
        await WaitToolTimingAsync(0.27f);

        await HornetStingShardPower.ApplyShardAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars.Damage.BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
