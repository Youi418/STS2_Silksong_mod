using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「投线器」：普通，1 费 / 弹药 3(4)，攻击 / 单体；
/// 造成 1(2) 点伤害，抽 1(2) 张牌并获得 2 点灵丝。
/// 原版表现：Linecaster Throw（9 帧 @12 FPS = 0.75s）→ 第 3 帧 0.25s 甩出白色细丝线（Line2D）+
/// pin_fly（1.2×）钩针飞向目标 0.22s → 钩中瞬间（0.47s）结算伤害 + 抽牌 + 回丝 → 拉扯停顿 0.08s →
/// 迅速卷线拉回 0.20s（卷线开始瞬间播 tool_cast_reel.ogg）。
/// </summary>
public sealed class HornetCastReel : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_cast_reel";
    private const string SilkVarName = "Silk";
    private const decimal SilkGain = 2m;

    public HornetCastReel()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(1m, ValueProp.Move),
        new CardsVar(1),
        new DynamicVar(SilkVarName, SilkGain)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            LinecasterThrowAnimName,
            vfxName: null,
            sfxPath: null,
            fps: LinecasterThrowFps);

        Vector2? originOpt = GetToolCastOrigin(base.Owner.Creature);
        Vector2? targetOpt = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        // 第 3 帧（0.25s）甩出丝线与钩针；卷线回拉开始瞬间才播放 tool_cast_reel.ogg。
        await WaitToolTimingAsync(0.25f);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolCastReelHook(
                originOpt.Value,
                targetOpt.Value,
                outboundDuration: 0.22f,
                holdDuration: 0.08f,
                inboundDuration: 0.20f,
                scale: 1.2f,
                onReelStart: () => HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCastReelSfx));
        }

        // 等钩针飞行 0.22s 钩中目标（总计 0.47s）后结算伤害、抽牌与回丝。
        await WaitToolTimingAsync(0.22f);

        await ExecuteRedToolAttackAsync(this, choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue);

        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
        await SilkResource.GainSilk(base.Owner, base.DynamicVars[SilkVarName].IntValue, this);

        // 钩中后的拉扯停顿 0.08s + 迅速卷线拉回 0.20s（保持完整 0.75s Linecaster Throw 动作时长）。
        await WaitToolTimingAsync(0.08f);
        await WaitToolTimingAsync(0.20f);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
