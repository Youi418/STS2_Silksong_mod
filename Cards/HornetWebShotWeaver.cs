using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「编织者丝弹」（Silkshot · Weaver）：稀有，2 费 / X 灵丝 / 弹药 1(2)，攻击 / 全体；
/// 打出时读取并消耗当前全部灵丝 X（0 丝亦可打出），对全体敌人造成 20 + 6(9) × X 点伤害。
/// 原版表现：webshot_fire_weaver（9 帧 @15 FPS = 0.60s）本体 + WeaponVfx 同步播 webshot_antic_gun_weaver
/// （7 帧 @16 FPS，像素锁定枪身）+ 枪口 Additive 蓄力环 antic_00..07（18 FPS）+ tool_webshot_weaver_antic.ogg →
/// 0.44s 开火：WeaponVfx 切换 webshot_muzzle_weaver（12 FPS）+ tool_webshot_fire.ogg + 退壳 +
/// rune_flash / impact_0 / 水平磁轨主光束 beam_trail（亮 0.14s 收束）+ beam_end 消散 + 每名敌人 impact_1/2，
/// 并同步结算全体伤害。
/// </summary>
public sealed class HornetWebShotWeaver : HornetWebShotCard, IHornetVariableSilkCostCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_web_shot_weaver";
    private const string PerSilkDamageVar = "PerSilk";
    private const decimal BaseDamage = 20m;
    private const decimal BasePerSilkDamage = 6m;

    public HornetWebShotWeaver()
        : base(2, CardRarity.Rare, TargetType.AllEnemies, AssetEntry, secondarySilkCost: null)
    {
    }

    /// <summary>编织者丝弹为 X 丝，无固定灵丝费用（0 丝亦可打出并被速射索重放）。</summary>
    public override int FixedSilkCost => 0;

    protected override int BaseAmmo => 1;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new DynamicVar(PerSilkDamageVar, BasePerSilkDamage)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner == null || combatState == null)
        {
            return;
        }

        // 打出时读取当前全部灵丝 X：大于 0 时全部消耗（0 丝亦可打出并造成基础 20 点伤害）。
        int silkCount = SilkResource.GetSilk(owner);
        if (silkCount > 0)
        {
            await SilkResource.SpendSilk(owner, silkCount, this);
        }

        decimal totalDamage = base.DynamicVars.Damage.BaseValue
                              + base.DynamicVars[PerSilkDamageVar].BaseValue * silkCount;

        PlayWebShotWeaverAnimation();

        Vector2? muzzleOpt = GetWebShotMuzzleOrigin(owner.Creature);

        // 0.00s 起：WeaponVfx 蓄力枪身层已在 PlayWebShotWeaverAnimation 内同步启动；
        // 枪口 Additive 蓄力环 antic_00..07（18 FPS，0.00~0.44s）+ 蓄力音效。
        if (muzzleOpt.HasValue)
        {
            HornetCombatVfx.PlayToolWebShotRailgunAntic(muzzleOpt.Value);
        }

        PlayWebShotWeaverAnticSfx();

        // 前 0.44s 蓄力，0.44s 开火瞬间切换枪口层并触发 5 层原版磁轨炮演出。
        await WaitToolTimingAsync(WebShotWeaverFireDelay);
        PlayWebShotWeaponLayer(WebShotMuzzleWeaverAnimName, WebShotMuzzleFps);
        PlayWebShotFireSfx();
        if (muzzleOpt.HasValue)
        {
            Vector2 muzzlePos = muzzleOpt.Value;
            List<Vector2> enemyCenters = [];
            float enemyRightX = float.MinValue;
            foreach (Creature enemy in SnapshotAliveEnemies(combatState))
            {
                Vector2? center = HornetCombatVfx.GetCreatureCenter(enemy);
                if (center.HasValue)
                {
                    enemyCenters.Add(center.Value);
                    if (center.Value.X > enemyRightX)
                    {
                        enemyRightX = center.Value.X;
                    }
                }
            }

            float beamEndX;
            if (enemyCenters.Count > 0)
            {
                beamEndX = enemyRightX + 180f;
            }
            else
            {
                Vector2? enemySideCenter = HornetCombatVfx.GetEnemySideCenter(combatState);
                beamEndX = enemySideCenter.HasValue ? enemySideCenter.Value.X + 190f : muzzlePos.X + 600f;
            }

            // 磁轨光束严格水平向右发射：终点 Y 永远等于枪口 muzzlePos.Y。
            HornetCombatVfx.PlayToolWebShotWeaverRailgun(muzzlePos, beamEndX, enemyCenters);
        }

        await DamageCmd.Attack(totalDamage)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .TargetingAllOpponents(combatState)
            .Execute(choiceContext);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[PerSilkDamageVar].UpgradeValueBy(3m);
    }
}
