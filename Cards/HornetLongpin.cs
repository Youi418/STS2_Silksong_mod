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
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「长针」：普通，1 费 / 弹药 3(4)，攻击 / 单体；
/// 造成 11(15) 点伤害；若目标拥有格挡，伤害翻倍。
/// 使用 <see cref="CalculatedDamageVar"/> 动态计算（<c>CalculationBase=11(15)</c>、<c>ExtraDamage=11(15)</c>、
/// 目标格挡 &gt; 0 时倍率 1，否则 0），卡面在战斗外/手牌/商店/图鉴均正确显示 11(15)，悬停有格挡目标动态翻倍为 22(30)。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect + tool_longpin.ogg →
/// 按 [Fisherpin] Speed=35（明显重于直针 60）：fisherpin_fly（20 FPS，朝右不翻，1.30×，银色重拖尾）穿透飞行 0.34s →
/// fisherpin_thunk（20 FPS，0.25s）+ 钉入停顿 0.20s 后淡出；等 0.39s 后结算。
/// </summary>
public sealed class HornetLongpin : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.Static(StaticHoverTip.Block));

    private const string AssetEntry = "silksong_mod_card_hornet_longpin";
    private const string CalculationBaseVarName = "CalculationBase";
    private const string ExtraDamageVarName = "ExtraDamage";
    private const string CalculatedDamageVarName = "CalculatedDamage";
    private const decimal IncreaseMultiplierWhenBlocked = 1m;

    public HornetLongpin()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new CalculationBaseVar(11m),
        new ExtraDamageVar(11m),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier(
            static (_, target) => target != null && target.Block > 0 ? IncreaseMultiplierWhenBlocked : 0m)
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
        Vector2? targetOpt = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolLongpinSfx);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolLongpinProjectile(originOpt.Value, targetOpt.Value, travelDuration: 0.34f, scale: 1.30f);
        }

        // 等飞行 0.34s 穿透抵达（总计 0.05s + 0.34s = 0.39s）后结算。
        await WaitToolTimingAsync(0.34f);

        decimal damage = ((CalculatedVar)base.DynamicVars[CalculatedDamageVarName]).Calculate(cardPlay.Target);
        await ExecuteRedToolAttackAsync(this, choiceContext, cardPlay, damage);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[CalculationBaseVarName].UpgradeValueBy(4m);
        base.DynamicVars[ExtraDamageVarName].UpgradeValueBy(4m);
    }
}
