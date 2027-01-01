using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;
using STS2RitsuLib.Combat.SecondaryResources;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 白卡「十字绣」（Cross Stitch）：1 费 / 4(3) 灵丝，罕见技能，保留；
/// 无格挡；获得 1 层【弹反】（<see cref="HornetParryPower"/>，可叠加）：
/// 完全抵消单个敌人下一次完整攻击行动的全部伤害（含该敌人的多段攻击），该攻击行动结束后消耗 1 层
/// 并反击 6(10) 点【强制真实伤害】（反击享受萨满/伏特丝灵丝技能增伤，伏特丝追加 1 次雷击伤害）。
/// 升级：反击伤害 6 → 10，且灵丝消耗 4 → 3（白槽织入后 3 → 2）；升级保持 1 费。
/// 源码级架势演出：Parry Stance Ground（5 帧 / 14 fps）+ Parry Stance Flash（4 帧 / 20 fps）
/// + Parry Thread（4 有效帧 / 18 fps）+ 原版架势音效 hornet_parry_prepare.wav。
/// </summary>
public sealed class HornetCrossStitch : HornetSilkSkillCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetParryPower>(),
            HoverTipFactory.FromPower<HornetVoltFilamentPower>());

    public const string AnimName = "cross_stitch_stance";
    private const string CounterDamageVar = "CounterDamage";
    private const float StanceFps = 18f;
    private const float FlashFps = 28f;
    private const float ThreadFps = 25f;
    private const int UpgradedSilkCost = 3;

    public HornetCrossStitch()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "silksong_mod_card_hornet_cross_stitch")
    {
    }

    protected override bool ModeDependentForcedTrueDamageKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        SilksongModSettings.HighCeilingMode
            ? [CardKeyword.Retain, SilkKeywords.ForcedTrueDamageKeyword]
            : [CardKeyword.Retain];

    public override bool GainsBlock => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(CounterDamageVar, 6m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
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

            if (voltActive && HornetCombatVfx.HasFrames(ZapFrame))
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

        if (voltActive)
        {
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltOverlaySfx);
        }

        await Cmd.CustomScaledWait(0.22f, 0.28f);

        decimal counterDamage = base.DynamicVars[CounterDamageVar].BaseValue;
        if (counterDamage > 0m)
        {
            await HornetParryPower.ApplyParryAsync(
                choiceContext,
                base.Owner.Creature,
                counterDamage,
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
        base.DynamicVars[CounterDamageVar].UpgradeValueBy(4m);
        // 升级后固定灵丝消耗 4 → 3（白槽织入 -1 后 3 → 2）。
        this.SecondaryCosts().Set(SilkResource.Id, UpgradedSilkCost);
    }
}
