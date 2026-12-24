using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「十字绣」（Cross Stitch）：0 费 / 4 灵丝，罕见技能，保留；
/// 获得 9(13) 点格挡并获得【弹反】：敌人下次攻击伤害减半，且立即对攻击自己的敌人反击 15(22) 点伤害。
/// 源码级架势演出：Parry Stance Ground（5 帧 / 14 fps）+ Parry Stance Flash（4 帧 / 20 fps）
/// + Parry Thread（4 有效帧 / 18 fps）+ 原版架势音效 hornet_parry_prepare.wav。
/// </summary>
public sealed class HornetCrossStitch : HornetSilkSkillCard
{
    public const string AnimName = "cross_stitch_stance";
    private const string CounterDamageVar = "CounterDamage";
    private const float StanceFps = 18f;
    private const float FlashFps = 28f;
    private const float ThreadFps = 25f;

    public HornetCrossStitch()
        : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "silksong_mod_card_hornet_cross_stitch")
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Retain
    ];

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(9m, ValueProp.Move),
        new DynamicVar(CounterDamageVar, 15m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        // 原版 Parry Start：播放 Parry Stance Ground + 原版架势音效 + Parry Stance Flash + Parry Thread。
        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            AnimName,
            vfxName: null,
            sfxPath: SilksongAssetPaths.CrossStitchPrepareSfx,
            fps: StanceFps);

        bool voltActive = HornetVoltFilamentPower.IsActiveFor(base.Owner.Creature);
        Vector2? ownerCenter = HornetCombatVfx.GetCreatureCenter(base.Owner.Creature);
        if (ownerCenter.HasValue)
        {
            if (HornetCombatVfx.HasFrames(StanceFlashFrame))
            {
                HornetCombatVfx.PlayAtPosition(
                    ownerCenter.Value + new Vector2(10f, 18f),
                    StanceFlashFrame,
                    fps: FlashFps,
                    scale: 1.35f,
                    rotationRadians: 0.357f,
                    loops: 1);
            }

            if (HornetCombatVfx.HasFrames(ParryThreadFrame))
            {
                HornetCombatVfx.PlayAtPosition(
                    ownerCenter.Value + new Vector2(12f, -14f),
                    ParryThreadFrame,
                    fps: ThreadFps,
                    scale: 1.25f,
                    rotationRadians: 0.357f,
                    loops: 1);
            }

            if (voltActive)
            {
                if (HornetCombatVfx.HasFrames(ZapFrame))
                {
                    // 伏特丝：十字绣架势以 Additive 叠播紫电弧（cross_stitch_zap，6 帧 @20 FPS）。
                    HornetCombatVfx.PlayAtPosition(
                        ownerCenter.Value + new Vector2(12f, -14f),
                        ZapFrame,
                        fps: 20f,
                        scale: 1f,
                        rotationRadians: 0.357f,
                        loops: 1,
                        additive: true);
                }
            }
        }

        if (voltActive)
        {
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltOverlaySfx);
        }

        await Cmd.CustomScaledWait(0.22f, 0.28f);

        await CreatureCmd.GainBlock(base.Owner.Creature, base.DynamicVars.Block, cardPlay);

        int counterDamage = base.DynamicVars[CounterDamageVar].IntValue;
        if (counterDamage > 0)
        {
            // 层数 = 反击伤害；单回合内多次打出由 Counter 叠层累加反击伤害。
            await PowerCmd.Apply<HornetParryPower>(
                choiceContext,
                base.Owner.Creature,
                counterDamage,
                base.Owner.Creature,
                this);
        }
    }

    private static string StanceFlashFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("cross_stitch/stance_flash", "stance_flash", index);

    private static string ParryThreadFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("cross_stitch/parry_thread", "parry_thread", index);

    private static string ZapFrame(int index) =>
        index < 6 ? SilksongAssetPaths.ZapVfxFrame("cross_stitch_zap", index) : string.Empty;

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(4m);
        base.DynamicVars[CounterDamageVar].UpgradeValueBy(7m);
    }
}
