using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「深潜突袭」（Abyssal Dive）：稀有，1 费，技能，自身，<see cref="CardKeyword.Exhaust"/> 消耗。
/// 严格按 4 步顺序结算（严禁提前结束回合）：
/// 1. 对自身施加原版【灾厄】= 当前生命值 50%（向下取整；为 0 时不施加）；原生兼容永绽花与护佑钟净化；
/// 2. 复用亡虫囊+机制：施加原版 <see cref="RetainHandPower"/>（保留全部手牌）与 <see cref="HornetConserveEnergyPower"/>；
/// 3. 施加 <see cref="HornetAbyssalDivePower"/>：敌方每次攻击行动后全体反抽 10(14) 点无视力量伤害；
///    下回合开始破土爆发，获得 2(3) 能量、额外抽 2(3) 张牌，且本回合全部攻击伤害 +50%（独立乘区）；
/// 4. 前三步全部挂载完成后调用 <see cref="PlayerCmd.EndTurn"/> 强制结束本回合（canBackOut: false）。
/// 演出：脚下生成常驻 abyss_pool 黑池 + 失心蕾丝潜入武魂真身 → 大黄蜂实际沉入地下（Y+70、压扁、隐身）+ splash_in；
/// 敌方回合黑触须反抽；下回合 splash_out 破土 + 大黄蜂弹射回原位；位置/缩放/透明度/可见性与黑池在失败/死亡/移除时无条件兜底清理。
/// </summary>
public sealed class HornetAbyssalDive : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_abyssal_dive";
    private const string CounterDamageVarName = "CounterDamage";
    private const string EnergyNextTurnVarName = "EnergyNextTurn";
    private const string DrawNextTurnVarName = "DrawNextTurn";
    private const decimal BaseCounterDamage = 10m;
    private const int BaseEnergyNextTurn = 2;
    private const int BaseDrawNextTurn = 2;
    /// <summary>深潜入水时大黄蜂本体向下沉入黑池的位移（px）。</summary>
    private const float AbyssSinkY = 70f;
    private const float AbyssSubmergeDuration = 0.22f;

    public HornetAbyssalDive()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<DoomPower>(),
            HoverTipFactory.FromPower<HornetAbyssalDivePower>(),
            HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
            HornetHoverTips.ChargeSlash());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(CounterDamageVarName, BaseCounterDamage),
        new IntVar(EnergyNextTurnVarName, BaseEnergyNextTurn),
        new IntVar(DrawNextTurnVarName, BaseDrawNextTurn)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        Creature? self = owner?.Creature;
        if (owner == null || self == null || self.IsDead)
        {
            return;
        }

        // Step 1：施加原版【灾厄】（当前生命值 50%，向下取整；1 血时为 0 不施加，避免原地自爆）。
        int doomAmount = (int)Math.Floor(self.CurrentHp * 0.5m);
        if (doomAmount > 0)
        {
            await PowerCmd.Apply<DoomPower>(
                choiceContext,
                self,
                doomAmount,
                self,
                this);
        }

        if (self.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        // Step 2：挂载本回合末留牌 + 留费（复用亡虫囊+已验证机制）。
        await PowerCmd.Apply<RetainHandPower>(
            choiceContext,
            self,
            1m,
            self,
            this);
        await PowerCmd.Apply<HornetConserveEnergyPower>(
            choiceContext,
            self,
            1m,
            self,
            this);

        if (self.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            HornetAbyssalDivePower.RestoreVisualFor(self);
            return;
        }

        // Step 3：挂载双阶段潜伏 Power（敌方攻击行动后反抽 + 下回合破土回能抽牌增伤）。
        await HornetAbyssalDivePower.ApplyAbyssalDiveAsync(
            choiceContext,
            self,
            base.DynamicVars[CounterDamageVarName].BaseValue,
            (int)base.DynamicVars[EnergyNextTurnVarName].BaseValue,
            (int)base.DynamicVars[DrawNextTurnVarName].BaseValue,
            this);

        if (self.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            HornetAbyssalDivePower.RestoreVisualFor(self);
            return;
        }

        // 演出（Phase 1）：脚下生成常驻翻涌深渊黑池 → 失心蕾丝潜入武魂真身闪现 → 大黄蜂实际沉入地下 + splash_in 黑水花。
        bool endTurnRequested = false;
        try
        {
            HornetCombatVfx.SpawnAbyssDivePool(self, scale: 0.85f);
            Vector2? selfCenter = HornetCombatVfx.GetCreatureCenter(self);
            Vector2? enemyCenter = HornetCombatVfx.GetEnemySideCenter(base.CombatState);
            if (selfCenter.HasValue)
            {
                HornetCombatVfx.PlayLostLaceAbyssalDiveAvatar(selfCenter.Value, enemyCenter);
            }

            HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(self);
            visuals?.PlayAbyssalSubmerge(AbyssSubmergeDuration, AbyssSinkY);
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.LostLaceDiveInSfx);
            await Cmd.CustomScaledWait(0.20f, AbyssSubmergeDuration);

            if (self.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                HornetAbyssalDivePower.RestoreVisualFor(self);
                return;
            }

            // 沉入瞬间在脚下炸开 splash_in 深黑紫黑水花。
            Vector2? groundPoint = HornetCombatVfx.GetAbyssPoolGroundPoint(self);
            if (groundPoint.HasValue)
            {
                HornetCombatVfx.PlayAbyssSplash(groundPoint.Value, outward: false, scale: 1.85f);
            }

            // Step 4：所有前置状态挂载完毕后强制结束玩家回合（潜伏至下回合破土）。
            PlayerCmd.EndTurn(owner, canBackOut: false);
            endTurnRequested = true;
        }
        finally
        {
            // 未成功请求结束回合（异常 / 战斗结束 / 角色死亡）时必销毁黑池并立即恢复本体位置/缩放/透明度/可见性。
            if (!endTurnRequested)
            {
                HornetAbyssalDivePower.RestoreVisualFor(self);
            }
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[CounterDamageVarName].UpgradeValueBy(4m);
        base.DynamicVars[EnergyNextTurnVarName].UpgradeValueBy(1m);
        base.DynamicVars[DrawNextTurnVarName].UpgradeValueBy(1m);
    }
}
