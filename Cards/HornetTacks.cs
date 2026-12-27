using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「钉刺」：普通，1 费 / 弹药 2(3)，技能 / 自身；
/// 获得 6(9) 点格挡，并施加本回合 <see cref="HornetTacksPower"/>：本回合敌人每次攻击你时
/// （含被格挡完全挡住），反受 6(9) 点伤害（<see cref="ValueProp.Unpowered"/>）并永久失去 1 点力量。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect →
/// 按 [Tacks R] 抛洒 3 枚 tack_fly（15 FPS，1.25×，0.27s 落地）→ 落地瞬间播 tool_tack_land.ogg +
/// tack_settle（5 帧 @12 FPS = 0.42s）+ 地面停留 0.25s 后淡出；等 0.32s（0.05s + 0.27s）后获格挡并上 Power。
/// 反伤触发时由 Power 播放 tool_tack_hit.ogg 与目标处短促受击 VFX。
/// </summary>
public sealed class HornetTacks : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.Static(StaticHoverTip.Block),
            HoverTipFactory.FromPower<HornetTacksPower>(),
            HoverTipFactory.FromPower<StrengthPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_tacks";
    private const string TacksDamageVarName = "TacksDamage";

    private static readonly Vector2 GroundPointOffset = new(185f, 118f);

    public HornetTacks()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    protected override int BaseAmmo => 2;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new BlockVar(6m, ValueProp.Move),
        new DynamicVar(TacksDamageVarName, 6m)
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
        Vector2? groundOpt = GetToolFrontPoint(base.Owner.Creature, GroundPointOffset);

        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        if (originOpt.HasValue && groundOpt.HasValue)
        {
            HornetCombatVfx.PlayToolTackScatter(originOpt.Value, groundOpt.Value, scale: 1.25f);
        }

        // 等 0.27s 落地（总计 0.05s + 0.27s = 0.32s）瞬间播落地音效、获格挡并上 Power。
        await WaitToolTimingAsync(0.27f);

        SilksongMod.Audio.HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolTackLandSfx);

        await CreatureCmd.GainBlock(base.Owner.Creature, base.DynamicVars.Block, cardPlay);

        await HornetTacksPower.ApplyTacksAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[TacksDamageVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
        base.DynamicVars[TacksDamageVarName].UpgradeValueBy(3m);
    }
}
