using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Powers;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「生质液瓶」：罕见，1 费 / 弹药 1（升级不加弹药），技能 / 自身；
/// 获得 9(13) 点【生质护甲】（<see cref="HornetPlasmiumRules.GainArmorAsync"/>），
/// 当前持有的【生质护甲】达到 15 点后立即激活【生质过载】（每回合开始自动获得 5 点【生质护甲】）。
/// 原版表现：带本体持针的 Syringe_Antic（5 帧）→ Syringe_Hit（3 帧）→ Syringe_End（1 帧）共 9 帧 @13 FPS ≈ 0.69s；
/// 0.38s 扎入瞬间播 tool_plasmium_inject.ogg（lifeblood_burst）+ 身上 Additive syringe_flash（15 FPS）+ 淡蓝色闪光并结算；
/// 生质过载每回合自动回盾播放 tool_plasmium_regen.ogg。
/// </summary>
public sealed class HornetPlasmiumPhial : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromPower<HornetPlasmiumArmorPower>(),
            HoverTipFactory.FromPower<HornetPlasmiumOverloadPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_plasmium_phial";
    private const string SyringeInjectAnimName = "syringe_inject";
    private const string ArmorVarName = "Armor";
    private const decimal BaseArmor = 9m;
    private const decimal UpgradeArmorDelta = 4m;

    /// <summary>Syringe_Antic 5 帧 @13 FPS ≈ 0.38s（第 5 帧扎入瞬间）。</summary>
    private const float InjectMoment = 0.38f;

    /// <summary>扎入后剩余动画余韵 ≈ 0.31s（总 9 帧 @13 FPS ≈ 0.69s）。</summary>
    private const float AnimRemain = 0.31f;

    private const float SyringeFlashScale = 1.1f;
    private static readonly Color BodyFlashColor = new(0.72f, 0.88f, 1.0f, 1f);

    public HornetPlasmiumPhial()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override int UpgradeAmmoDelta => 0;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DynamicVar(ArmorVarName, BaseArmor)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        // 《丝之歌》原版带本体持针的 Syringe_Antic（5 帧）→ Syringe_Hit（3 帧）→ Syringe_End（1 帧）共 9 帧 @13 FPS ≈ 0.69s。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            SyringeInjectAnimName,
            vfxName: null,
            sfxPath: null,
            fps: HornetCreatureVisuals.SyringeInjectFps);

        // 第 5 帧扎入瞬间（0.38s）：注射爆发音效 + 身上 Additive 淡蓝 syringe_flash + 淡蓝色闪光并结算生质护甲。
        await WaitToolTimingAsync(InjectMoment);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolPlasmiumInjectSfx);
        Vector2? bodyPosOpt = HornetCombatVfx.GetCreatureCenter(owner.Creature);
        if (bodyPosOpt.HasValue)
        {
            HornetCombatVfx.PlayToolSyringeFlash(bodyPosOpt.Value, scale: SyringeFlashScale);
        }

        HornetCreatureVisuals.TryFlashBodyForCreature(owner.Creature, BodyFlashColor, 0.30f);

        await HornetPlasmiumRules.GainArmorAsync(
            choiceContext,
            owner.Creature,
            base.DynamicVars[ArmorVarName].BaseValue,
            owner.Creature,
            this);

        await WaitToolTimingAsync(AnimRemain);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[ArmorVarName].UpgradeValueBy(UpgradeArmorDelta);
    }
}
