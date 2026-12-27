using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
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
/// 红色工具「跳蚤秘酿」：稀有，1 费 / 弹药 2(3)，技能 / 自身；
/// 本回合获得 2 点能量并抽 2(3) 张牌；施加 3(4) 层 <see cref="HornetFleaBrewPower"/>：
/// 本回合每打出 1 张攻击牌，额外获得 3(4) 点格挡（回合末移除）。
/// 原版表现：本体动作 flea_brew（Charge_Up 10 帧 @18 FPS = 0.56s）+ 同步 Additive 叠播 charge_up_burst（10 帧 @18 FPS）
/// + 第 3 帧（0.17s）播 tool_flea_brew.ogg 并结算效果。
/// </summary>
public sealed class HornetFleaBrew : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.Static(StaticHoverTip.Block),
            HoverTipFactory.FromPower<HornetFleaBrewPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_flea_brew";
    private const string FleaBrewAnimName = "flea_brew";
    private const float FleaBrewFps = HornetCreatureVisuals.FleaBrewFps;

    /// <summary>Charge_Up 10 帧 @18 FPS；第 3 帧 0.17s 触发。</summary>
    private const float TriggerMoment = 3f / 18f;

    /// <summary>触发后剩余动画余韵 7 帧 @18 FPS ≈ 0.39s。</summary>
    private const float AnimRemain = 7f / 18f;

    private const float ChargeUpBurstScale = 1.15f;
    private const int BaseEnergy = 2;
    private const int BaseDraw = 2;
    private const decimal BasePowerAmount = 3m;

    public HornetFleaBrew()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    /// <summary>不享受红槽洗牌自动装填（织入红槽仍正常给予初始弹药 +1）。</summary>
    public override bool AllowRedSlotShuffleReload => false;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new EnergyVar(BaseEnergy),
        new CardsVar(BaseDraw),
        new PowerVar<HornetFleaBrewPower>(BasePowerAmount)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        // 《丝之歌》原版 Charge_Up（10 帧 @18 FPS ≈ 0.56s）+ 同步在身上 Additive 叠播 Charge_Up_Burst（10 帧 @18 FPS）。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            FleaBrewAnimName,
            vfxName: null,
            sfxPath: null,
            fps: FleaBrewFps);

        Vector2? bodyPosOpt = HornetCombatVfx.GetCreatureCenter(owner.Creature);
        if (bodyPosOpt.HasValue)
        {
            HornetCombatVfx.PlayToolChargeUpBurst(bodyPosOpt.Value, scale: ChargeUpBurstScale);
        }

        // 第 3 帧（0.17s）播 tool_flea_brew.ogg + 向上喷涌一波金色气泡，并结算 +2 费、抽牌、上跳蚤秘酿 Power。
        await WaitToolTimingAsync(TriggerMoment);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolFleaBrewSfx);
        if (bodyPosOpt.HasValue)
        {
            HornetCombatVfx.PlayToolFleaBrewBubbleBurst(bodyPosOpt.Value);
        }

        await PlayerCmd.GainEnergy(base.DynamicVars.Energy.BaseValue, owner);
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, owner);
        await PowerCmd.Apply<HornetFleaBrewPower>(
            choiceContext,
            owner.Creature,
            base.DynamicVars["HornetFleaBrewPower"].BaseValue,
            owner.Creature,
            this);

        await WaitToolTimingAsync(AnimRemain);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Cards.UpgradeValueBy(1m);
        base.DynamicVars["HornetFleaBrewPower"].UpgradeValueBy(1m);
    }
}
