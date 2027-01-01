using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「齿轮蜂」：稀有，2 费 / 弹药 1（升级不加弹药），技能 / 自身；
/// 召唤 2 只【齿轮蜂】驻场（无数量上限，由 <see cref="HornetCogflyManager"/> 管理独立驻场视觉实体）；
/// 你的回合结束时，每只齿轮蜂依次冲向随机存活敌人造成 5(8) 点伤害（<c>ValueProp.Unpowered</c>，不吃力量）；
/// 协同追击：战斗中你的攻击牌每累计命中 3 次，场上所有齿轮蜂立即各协同攻击随机敌人 1 次（触发【花芯囊】中毒但不计入命中）。
/// 原版表现：ToolThrowAlt Q（8 帧 @40 FPS）→ 0.05s 出手播 tool_cogfly_summon.ogg → 召唤 2 只驻场齿轮蜂
/// （Knight Hatchling Cln 猩红机械齿轮蜂：spawn 6 帧 @16 FPS 展开 → fly 6 帧 @16 FPS 盘旋循环，FlipH 朝右）→
/// 回合末 charge 蓄力 0.15s → dash 冲撞 + tool_cogfly_dash.ogg → burst 爆裂火花并结算 5(8) 伤 → 飞回切回 fly。
/// </summary>
public sealed class HornetCogworkFlier : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HornetHoverTips.Cogfly());

    private const string AssetEntry = "silksong_mod_card_hornet_cogwork_flier";
    private const string DamageVarName = "Damage";
    private const decimal BaseCogflyDamage = 5m;
    private const decimal UpgradeCogflyDamageDelta = 3m;

    public HornetCogworkFlier()
        : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override int UpgradeAmmoDelta => 0;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DynamicVar(DamageVarName, BaseCogflyDamage)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            ToolThrowAltAnimName,
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowAltFps);

        int cogflyDamage = (int)base.DynamicVars[DamageVarName].BaseValue;

        await WaitToolTimingAsync(0.05f);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCogflySummonSfx);

        await HornetCogflyManager.SummonAsync(
            choiceContext,
            owner,
            HornetCogflyManager.SummonCountPerPlay,
            cogflyDamage,
            this);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[DamageVarName].UpgradeValueBy(UpgradeCogflyDamageDelta);
    }
}
