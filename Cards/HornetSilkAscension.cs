using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「灵丝升腾」：普通，1 费（升级保持 1 费），技能，自身；无抽牌效果，基础带【消耗】。
/// 使你当前的灵丝翻倍；若当前灵丝 ≤ 2，改为获得 3 点灵丝；升级仅追加【保留】。
/// 所有获得均走 <see cref="SilkResource.GainSilk"/>，溢出部分自动触发【丝轴延展器】溢出抽牌。
/// </summary>
public sealed class HornetSilkAscension : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_silk_ascension";
    private const string BindAnimName = "hunter_bind";
    private const string FallbackSilkVar = "FallbackSilk";
    private const int LowSilkThreshold = 2;

    public HornetSilkAscension()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(FallbackSilkVar, 3m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            BindAnimName,
            null,
            SilksongAssetPaths.HunterBindSfx,
            sfxGainOffsetDb: -3f);

        int current = SilkResource.GetSilk(base.Owner);
        int fallbackGain = base.DynamicVars[FallbackSilkVar].IntValue;
        int gain;
        if (current <= LowSilkThreshold)
        {
            gain = fallbackGain;
        }
        else
        {
            gain = current;
        }

        await SilkResource.GainSilk(base.Owner, gain, this);
    }

    protected override void OnUpgrade()
    {
        AddKeyword(CardKeyword.Retain);
    }
}
