using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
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
/// 红色工具「盐爆弹」：稀有，1 费 / 弹药 1(2)，技能 / 单体；
/// 对单个敌人施加 3(4) 层【盐蚀】（<see cref="HornetSaltErosionPower"/>），
/// 同时对主目标左右相邻的存活敌人各施加 1 层【盐蚀】（相邻判定复用长爪的敌人列表索引逻辑）。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect →
/// 按 ThrowVelocity=(14,20) 高抛物线投出 dust_bomb_lit（12 FPS，1.30×，飞行 0.36s）→
/// 抵达目标先播 dust_bomb_explode_antic（2 帧 @15 FPS = 0.13s）→ 爆炸瞬间播 tool_salt_burst.ogg +
/// dust_bomb_explode（3 帧 @20 FPS = 0.15s，1.55×）并施加盐蚀。
/// </summary>
public sealed class HornetDustpilo : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromPower<HornetSaltErosionPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_dustpilo";
    private const string SaltErosionVarName = "SaltErosion";
    private const decimal BaseSaltErosion = 3m;
    private const float BombTravelDuration = 0.36f;
    private const float BombAnticDuration = 2f / 15f;

    public HornetDustpilo()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DynamicVar(SaltErosionVarName, BaseSaltErosion)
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
            NextRegularToolThrowAnimName(),
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowFps);

        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        Vector2? targetCenterOpt = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        if (originOpt.HasValue && targetCenterOpt.HasValue)
        {
            HornetCombatVfx.PlayToolDustBombLob(originOpt.Value, targetCenterOpt.Value, duration: BombTravelDuration, scale: 1.30f);
        }

        // 等 0.36s 抛物线 + 0.13s 引爆前摇（总计 0.54s）到爆炸瞬间，才播盐爆音并施加盐蚀。
        await WaitToolTimingAsync(BombTravelDuration + BombAnticDuration);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolSaltBurstSfx);

        Creature? target = cardPlay.Target;
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<HornetSaltErosionPower>(
            choiceContext,
            target,
            base.DynamicVars[SaltErosionVarName].BaseValue,
            owner.Creature,
            this);

        ICombatState? combatState = base.CombatState;
        IReadOnlyList<Creature>? enemies = combatState?.Enemies;
        if (enemies == null)
        {
            return;
        }

        int index = -1;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (ReferenceEquals(enemies[i], target))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return;
        }

        if (index - 1 >= 0)
        {
            await ApplyAdjacentSaltAsync(choiceContext, owner.Creature, enemies[index - 1], this);
        }

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        if (index + 1 < enemies.Count)
        {
            await ApplyAdjacentSaltAsync(choiceContext, owner.Creature, enemies[index + 1], this);
        }
    }

    private static async Task ApplyAdjacentSaltAsync(
        PlayerChoiceContext choiceContext,
        Creature applier,
        Creature? adjacent,
        HornetDustpilo card)
    {
        if (applier.IsDead
            || adjacent == null
            || adjacent.IsDead
            || adjacent.Side == applier.Side
            || !adjacent.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<HornetSaltErosionPower>(choiceContext, adjacent, 1m, applier, card);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[SaltErosionVarName].UpgradeValueBy(1m);
    }
}
