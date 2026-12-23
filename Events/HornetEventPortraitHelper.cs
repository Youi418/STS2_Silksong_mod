using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace SilksongMod.Events;

/// <summary>
/// 模组事件插图切换与预加载辅助（纯本地表现层，不参与联机同步/战斗逻辑）：
/// - <see cref="AppendExistingPath"/>：将已导入的模组事件插图登记到 <c>EventModel.GetAssetPaths</c> 预加载列表；
/// - <see cref="TrySetLocalPortrait"/>：反编译核实 <see cref="NEventRoom.SetPortrait"/> 仅影响本地事件房间的
///   <c>%Portrait</c> 节点；全程带 <see cref="LocalContext.IsMe"/> 守卫，纹理统一使用
///   <see cref="ResourceLoader.CacheMode.Reuse"/> 复用，不保留任何静态 Texture 强引用。
/// </summary>
internal static class HornetEventPortraitHelper
{
    /// <summary>路径存在性 O(1) 缓存（只缓存 bool 与路径字符串，不缓存 Texture 实例）。</summary>
    private static readonly Dictionary<string, bool> PathExistsCache = new(StringComparer.Ordinal);

    public static bool PathExists(string? portraitPath)
    {
        if (string.IsNullOrWhiteSpace(portraitPath))
        {
            return false;
        }

        if (!PathExistsCache.TryGetValue(portraitPath, out bool exists))
        {
            exists = ResourceLoader.Exists(portraitPath);
            PathExistsCache[portraitPath] = exists;
        }

        return exists;
    }

    /// <summary>将存在的事件插图路径去重追加到预加载列表。</summary>
    public static void AppendExistingPath(ICollection<string> paths, string? portraitPath)
    {
        if (paths == null
            || string.IsNullOrWhiteSpace(portraitPath)
            || !PathExists(portraitPath)
            || paths.Contains(portraitPath))
        {
            return;
        }

        paths.Add(portraitPath);
    }

    /// <summary>
    /// 仅本地玩家端切换当前事件房间插图：守卫 <c>Owner != null && LocalContext.IsMe(Owner)</c>，
    /// 使用 <see cref="ResourceLoader.CacheMode.Reuse"/> 加载 Texture2D 后调用 <see cref="NEventRoom.SetPortrait"/>。
    /// </summary>
    public static bool TrySetLocalPortrait(EventModel? eventModel, string? portraitPath)
    {
        if (eventModel?.Owner == null
            || !LocalContext.IsMe(eventModel.Owner)
            || string.IsNullOrWhiteSpace(portraitPath)
            || !PathExists(portraitPath))
        {
            return false;
        }

        NEventRoom? room = NEventRoom.Instance;
        if (room == null || !GodotObject.IsInstanceValid(room))
        {
            return false;
        }

        Texture2D? texture = ResourceLoader.Load<Texture2D>(portraitPath, null, ResourceLoader.CacheMode.Reuse);
        if (texture == null || !GodotObject.IsInstanceValid(texture))
        {
            return false;
        }

        room.SetPortrait(texture);
        return true;
    }
}
