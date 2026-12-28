using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Relics;
using SilksongMod.Relics;
using SilksongMod.UI.CrestMenu;

namespace SilksongMod.Mechanics;

/// <summary>
/// 顶部遗物栏中大黄蜂纹章遗物的动态图标切换：
/// - 激活纹章（<see cref="RelicStatus.Active"/>）：使用 <see cref="HornetCrestLayoutData.GetDefinition"/> 取得
///   对应 <c>crest_*_glow.png</c> 白色辉光图案，复用 <see cref="ResourceLoader.CacheMode.Reuse"/> 加载并隐藏 Outline，避免重影；
/// - 未激活纹章（<see cref="RelicStatus.Disabled"/>）：恢复原版暗灰细线遗物图标与 Outline；
/// - 在 NRelicInventoryHolder 刷新状态、NRelic 重载及纹章切换同步后被调用，确保无需重进房间即可实时刷新。
/// </summary>
public static class HornetCrestRelicVisuals
{
    public static void RefreshInventoryHolder(NRelicInventoryHolder? holder)
    {
        if (holder == null || !GodotObject.IsInstanceValid(holder))
        {
            return;
        }

        NRelic? relicNode;
        try
        {
            relicNode = holder.Relic;
        }
        catch (Exception)
        {
            return;
        }

        RefreshRelicNode(relicNode);
    }

    public static void RefreshRelicNode(NRelic? relicNode)
    {
        if (relicNode == null || !GodotObject.IsInstanceValid(relicNode))
        {
            return;
        }

        // 高频 NRelic.Reload 会经过此处：先判定模型类型，非大黄蜂纹章遗物直接零开销返回。
        RelicModel? model;
        try
        {
            model = relicNode.Model;
        }
        catch (Exception)
        {
            return;
        }

        if (model is not HornetCrestRelic crest)
        {
            return;
        }

        TextureRect? icon = relicNode.Icon;
        TextureRect? outline = relicNode.Outline;
        if (icon == null || outline == null || !GodotObject.IsInstanceValid(icon) || !GodotObject.IsInstanceValid(outline))
        {
            return;
        }

        if (crest.Status == RelicStatus.Active)
        {
            HornetCrestDefinition? definition = HornetCrestLayoutData.GetDefinition(crest);
            Texture2D? glowTexture = definition != null && !string.IsNullOrEmpty(definition.GlowTexturePath)
                ? HornetCrestLayoutData.LoadTexture(definition.GlowTexturePath)
                : null;
            if (glowTexture != null)
            {
                if (!ReferenceEquals(icon.Texture, glowTexture))
                {
                    icon.Texture = glowTexture;
                }

                outline.Visible = false;
                return;
            }
        }

        // 未激活 / 无辉光：恢复原生暗灰细线遗物图标（灰显由 holder 的 Modulate 逻辑负责）。
        Texture2D baseIcon = model.Icon;
        Texture2D baseOutline = model.IconOutline;
        if (!ReferenceEquals(icon.Texture, baseIcon))
        {
            icon.Texture = baseIcon;
        }

        if (!ReferenceEquals(outline.Texture, baseOutline))
        {
            outline.Texture = baseOutline;
        }

        outline.Visible = true;
    }

    /// <summary>仅当 NRelic 位于顶部遗物栏 NRelicInventoryHolder 下时应用纹章辉光图标。</summary>
    public static void RefreshIfTopBarRelic(NRelic? relicNode)
    {
        if (relicNode == null || !GodotObject.IsInstanceValid(relicNode))
        {
            return;
        }

        if (relicNode.GetParent() is NRelicInventoryHolder)
        {
            RefreshRelicNode(relicNode);
        }
    }

    /// <summary>主动刷新顶部遗物栏中所有大黄蜂纹章遗物图标（切换纹章 / 同步状态后调用）。</summary>
    public static void RefreshTopBarInventory(Player? player = null)
    {
        try
        {
            IReadOnlyList<NRelicInventoryHolder>? relicNodes = NRun.Instance?.GlobalUi?.RelicInventory?.RelicNodes;
            if (relicNodes == null)
            {
                return;
            }

            for (int i = 0; i < relicNodes.Count; i++)
            {
                NRelicInventoryHolder? holder = relicNodes[i];
                if (holder == null || !GodotObject.IsInstanceValid(holder))
                {
                    continue;
                }

                NRelic? relicNode = holder.Relic;
                if (relicNode == null)
                {
                    continue;
                }

                RelicModel? model;
                try
                {
                    model = relicNode.Model;
                }
                catch (Exception)
                {
                    continue;
                }

                if (model is not HornetCrestRelic crest)
                {
                    continue;
                }

                if (player != null && crest.IsMutable && crest.Owner != null && !ReferenceEquals(crest.Owner, player))
                {
                    continue;
                }

                RefreshRelicNode(relicNode);
            }
        }
        catch (Exception)
        {
            // 顶部遗物栏尚未初始化时安全忽略，后续 StatusChanged / Reload 会再次刷新。
        }
    }
}
