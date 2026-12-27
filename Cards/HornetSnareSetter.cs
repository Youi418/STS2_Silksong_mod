using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「陷阱设置器」：罕见，1 费 / 弹药 1（升级不加弹药），技能 / 自身；
/// 施加 <see cref="HornetSnarePower"/>（累计伤害 18(25)，可叠加）：你的回合结束时，
/// 所有意图攻击的存活敌人各受到累计伤害（<c>ValueProp.Unpowered</c>），随后移除。
/// 原版表现：Snare_Set_Start（4 帧）→ Land（5 帧）→ End（2 帧）@12 FPS ≈ 0.92s；0.33s 落地瞬间播
/// tool_snare_set.ogg + 前方地面展开 snare_ground_symbol 与 snare_loop（4 帧 @14 FPS 发光符文环）；
/// 回合末触发播 tool_snare_burst.ogg + 符文爆裂。
/// </summary>
public sealed class HornetSnareSetter : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromPower<HornetSnarePower>());

    private const string AssetEntry = "silksong_mod_card_hornet_snare_setter";
    private const string SnareSetAnimName = "snare_set";
    private const string SnareDamageVarName = "SnareDamage";
    private const decimal BaseSnareDamage = 18m;
    private const decimal UpgradeSnareDamageDelta = 7m;

    /// <summary>Snare_Set_Start 4 帧 @12 FPS ≈ 0.333s（落地瞬间）。</summary>
    private const float LandMoment = 4f / 12f;

    /// <summary>大黄蜂前方地面落点偏移（相对躯干中心，+129 为脚底基线）。</summary>
    private static readonly Vector2 SnareGroundOffset = new(150f, 129f);

    private const float SnareLoopScale = 0.78f;
    private const float SnareGroundSymbolScale = 0.9f;

    /// <summary>snare_loop（219×256）底部对齐地面时相对地面点的垂直偏移。</summary>
    private const float SnareLoopCenterOffsetY = -256f * SnareLoopScale * 0.5f + 6f;
    private const int SetupLoopCount = 3;

    public HornetSnareSetter()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override int UpgradeAmmoDelta => 0;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DynamicVar(SnareDamageVarName, BaseSnareDamage)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        // 《丝之歌》原版 Snare_Set_Start → Land → End 共 11 帧 @12 FPS ≈ 0.92s。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            SnareSetAnimName,
            vfxName: null,
            sfxPath: null,
            fps: HornetCreatureVisuals.SnareSetFps);

        await WaitToolTimingAsync(LandMoment);

        // 0.33s 落地瞬间：播 tool_snare_set.ogg + 前方地面展开 snare_ground_symbol 与 snare_loop（14 FPS 发光符文环）。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolSnareSetSfx);
        Vector2? groundPointOpt = GetToolFrontPoint(owner.Creature, SnareGroundOffset);
        if (groundPointOpt.HasValue)
        {
            Vector2 groundPoint = groundPointOpt.Value;
            HornetCombatVfx.PlayToolSnareGroundSymbol(groundPoint, scale: SnareGroundSymbolScale);
            HornetCombatVfx.PlayToolSnareEffect(
                groundPoint + new Vector2(0f, SnareLoopCenterOffsetY),
                scale: SnareLoopScale,
                loops: SetupLoopCount);
        }

        await HornetSnarePower.ApplySnareAsync(
            choiceContext,
            owner.Creature,
            base.DynamicVars[SnareDamageVarName].BaseValue,
            owner.Creature,
            this);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[SnareDamageVarName].UpgradeValueBy(UpgradeSnareDamageDelta);
    }
}
