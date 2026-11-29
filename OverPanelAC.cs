using System.Collections.Generic;
using UnityEngine;

namespace Oxide.Plugins
{
    [Info("OverPanelAC", "Gooseoma", "0.1.0")]
    [Description("Records combat signals during report and kill-streak observation windows")]
    public class OverPanelAC : RustPlugin
    {
        private sealed class Activity
        {
            public readonly Queue<float> Kills = new Queue<float>();
            public readonly Dictionary<int, float> Shots = new Dictionary<int, float>();
            public float Until;
            public string Trigger;
        }
        private readonly Dictionary<ulong, Activity> activity = new Dictionary<ulong, Activity>();

        private Activity State(ulong id)
        {
            if (!activity.TryGetValue(id, out var state)) activity[id] = state = new Activity();
            return state;
        }

        private void OnPlayerReported(BasePlayer reporter, string name, string targetId, string subject, string message, string type)
        {
            if (reporter == null || !string.Equals(type, "cheat", System.StringComparison.OrdinalIgnoreCase) ||
                !ulong.TryParse(targetId, out var id) || reporter.userID == id || BasePlayer.FindByID(id) == null) return;
            var state = State(id);
            if (Time.realtimeSinceStartup >= state.Until) state.Shots.Clear();
            state.Until = Time.realtimeSinceStartup + 300f;
            state.Trigger = "report";
        }

        private void OnWeaponFired(BaseProjectile weapon, BasePlayer player, ItemModProjectile mod, ProtoBuf.ProjectileShoot shot)
        {
            if (player == null || !activity.TryGetValue(player.userID, out var state) ||
                Time.realtimeSinceStartup >= state.Until || player.isMounted || shot?.projectiles?.Count != 1) return;
            var bullet = shot.projectiles[0];
            if (bullet == null || bullet.startVel.sqrMagnitude < 1f) return;
            if (state.Shots.Count >= 128) state.Shots.Clear();
            float angle = Vector3.Angle(player.eyes.HeadForward(), bullet.startVel);
            state.Shots.Remove(bullet.projectileID);
            if (angle >= 35f) state.Shots[bullet.projectileID] = angle;
        }

        private Dictionary<string, object> ReviewKill(ulong id, int projectileId)
        {
            float now = Time.realtimeSinceStartup;
            var state = State(id);
            while (state.Kills.Count > 0 && now - state.Kills.Peek() > 120f) state.Kills.Dequeue();
            state.Kills.Enqueue(now);
            if (state.Kills.Count >= 3)
            {
                if (now >= state.Until) state.Shots.Clear();
                if (now >= state.Until || state.Trigger != "report") state.Trigger = "streak";
                state.Until = now + 300f;
                state.Kills.Clear();
            }
            if (now >= state.Until) { state.Shots.Clear(); return null; }
            var result = new Dictionary<string, object> { ["trigger"] = state.Trigger };
            if (projectileId != 0 && state.Shots.TryGetValue(projectileId, out var angle)) result["angle"] = angle;
            state.Shots.Remove(projectileId);
            return result;
        }

        private void OnPlayerDisconnected(BasePlayer player, string reason) { activity.Remove(player.userID); }
    }
}
