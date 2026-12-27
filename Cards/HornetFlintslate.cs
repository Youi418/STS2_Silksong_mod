using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

using SilksongMod.Mechanics;
using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「燧石板」：罕见，1(0) 费 / 弹药 1(2)，技能 / 自身；
/// 施加 <see cref="HornetFlintstonePower"/>：本回合内你的【织针】攻击与【蓄力斩】伤害变为 1.5 倍（回合末移除）。
/// 原版表现：Flint_Strike_Ground_Pt1（6 帧）+ Pt2（8 帧）@15 FPS 共 0.93s；
/// 0.00s 播 tool_flintslate_antic.ogg + 身上 Additive flint_effect_pt1；0.40s 播 tool_flintslate.ogg +
/// 身上 Additive flint_effect_pt2 并施加燧石烈焰。
/// </summary>
public sealed class HornetFlintslate : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HornetHoverTips.ChargeSlash());

    private const string AssetEntry = "silksong_mod_card_hornet_flintslate";
    private const string FlintStrikeAnimName = "flint_strike";

    /// <summary>Flint_Strike_Ground_Pt1 6 帧 @15 FPS = 0.40s（Pt2 起始瞬间）。</summary>
    private const float Pt1Duration = 6f / 15f;

    /// <summary>Flint_Strike_Ground_Pt2 8 帧 @15 FPS ≈ 0.53s。</summary>
    private const float Pt2Duration = 8f / 15f;

    private const float FlintEffectScale = 0.46f;

    public HornetFlintslate()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        // 《丝之歌》原版 Flint_Strike_Ground_Pt1（6 帧）+ Pt2（8 帧）@15 FPS，共 14 帧 ≈ 0.93s。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            FlintStrikeAnimName,
            vfxName: null,
            sfxPath: null,
            fps: HornetCreatureVisuals.FlintStrikeFps);

        // 0.00s：Pt1 磨石前摇音效 + 大黄蜂身上 Additive 叠播 flint_effect_pt1（6 帧 @15 FPS）。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolFlintslateAnticSfx);
        Vector2? bodyPosOpt = HornetCombatVfx.GetCreatureCenter(owner.Creature);
        if (bodyPosOpt.HasValue)
        {
            HornetCombatVfx.PlayToolFlintEffect(bodyPosOpt.Value, pt2: false, scale: FlintEffectScale);
        }

        await WaitToolTimingAsync(Pt1Duration);

        // 0.40s（Pt2 开始瞬间）：引燃音效 + Additive flint_effect_pt2（6 帧 @15 FPS）+ 身前火星束迸发（flint_sparks）
        // + 施加燧石烈焰（Power 存续期间持续环绕火星光环）。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolFlintslateSfx);
        if (bodyPosOpt.HasValue)
        {
            HornetCombatVfx.PlayToolFlintEffect(bodyPosOpt.Value, pt2: true, scale: FlintEffectScale);
            HornetCombatVfx.PlayToolFlintIgnitionBurst(bodyPosOpt.Value + new Vector2(70f, -18f));
        }

        await PowerCmd.Apply<HornetFlintstonePower>(
            choiceContext,
            owner.Creature,
            1m,
            owner.Creature,
            this);

        await WaitToolTimingAsync(Pt2Duration);
    }

    protected override void OnUpgradeRedTool()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
