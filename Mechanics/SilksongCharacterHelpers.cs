using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Characters;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 标记接口：丝之歌模组中共享大黄蜂（Hornet）美术、音频、卡框特效、能量球与灵丝 UI 的角色。
/// 目前由「小黄蜂（LittleHornet）」与「大黄蜂（Hornet）」共同实现。
/// </summary>
public interface ISilksongHornetCharacter
{
}

/// <summary>
/// 丝之歌角色共享表现层判定工具（仅用于共享视觉/音频/灵丝 UI 等表现层）。
/// 玩法规则与小黄蜂专属补丁不得使用本工具放宽作用域，必须使用
/// <see cref="LittleHornetRules.IsLittleHornetPlayer"/> / <see cref="LittleHornetRules.IsLittleHornetCreature"/>。
/// </summary>
public static class SilksongCharacterHelpers
{
    public const string LittleHornetCharacterId = "SILKSONG_MOD_CHARACTER_LITTLE_HORNET";
    public const string HornetCharacterId = "SILKSONG_MOD_CHARACTER_HORNET";

    /// <summary>是否为新「大黄蜂（Hornet）」角色。</summary>
    public static bool IsHornetCharacter(CharacterModel? character)
    {
        return character != null
               && (character is Hornet
                   || string.Equals(character.Id.Entry, HornetCharacterId, System.StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>是否为「小黄蜂（Little Hornet）」角色。</summary>
    public static bool IsLittleHornetCharacter(CharacterModel? character)
    {
        return character != null
               && (character is LittleHornet
                   || string.Equals(character.Id.Entry, LittleHornetCharacterId, System.StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>是否同时共享大黄蜂视觉/音频/卡框/能量球/选人音频（小黄蜂与新大黄蜂均生效）。</summary>
    public static bool UsesHornetVisualsAndAudio(CharacterModel? character)
    {
        return character is ISilksongHornetCharacter
               || IsLittleHornetCharacter(character)
               || IsHornetCharacter(character);
    }

    public static bool UsesHornetVisualsAndAudio(Player? player)
    {
        return player != null && UsesHornetVisualsAndAudio(player.Character);
    }

    /// <summary>是否启用共享灵丝副资源（0～9 上限、计数器可见、悬停提示实时读取）。</summary>
    public static bool UsesSilkResource(CharacterModel? character)
    {
        return UsesHornetVisualsAndAudio(character);
    }

    public static bool UsesSilkResource(Player? player)
    {
        return player != null
               && (UsesSilkResource(player.Character)
                   || player.GetRelic<LittleHornetStarterRelic>() != null);
    }

    public static bool UsesSilkResource(Creature? creature)
    {
        return creature?.Player != null && UsesSilkResource(creature.Player);
    }
}
