// 2026-12-25 (Claude): a resident comes to see the hero in the morning: over the bridge to the fire, waits there, has a look at the field after the talk, and goes home
// before noon. Who comes and what is said: Rules/HomeVisits.cs. The walking is the same as in town (NpcIdle). 建议
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public partial class HomeArea
    {
        NpcIdle caller; Spot callerSpot; string callerKey; int callerDay, checkedDay, toldAt; bool parting; float gone;
        const float WalksIn = 7f;      // metres of path before the fire: far enough to be out of the picture

        void TendVisit()
        {
            if (!caller)
            {
                if (checkedDay == S.day || Session.Clock.Paused || Session.Battle != null || GameSession.Store.ReadOnly) return;
                checkedDay = S.day; if (HomeVisits.Guest(S) is { } key && walk) Welcome(key);
                return;
            }
            if (gone > 0)
            {
                gone -= Time.deltaTime; caller.transform.localScale = Vector3.one * Mathf.Clamp01(gone / .3f);
                if (gone <= 0) SeeOff();
                return;
            }
            if (toldAt < 0 && HomeVisits.Received(S)) toldAt = S.clock;
            if (!parting && CallerPlace(S.clock) == "bridge" && !Session.Clock.Paused)
            {
                parting = true; callerSpot.label = $"{GameData.Npcs[callerKey].name} · 要回镇上了";
                if (Session.player && Vector3.Distance(Session.player.position, caller.transform.position) < 9) caller.Say(HomeVisits.Bye(S, callerKey), HandAct.Wave);
            }
            var l = Layout; var end = HomeIslandLayout.TileToWorld(l.BridgeTile.x + .7f, l.BridgeTile.y + .2f);
            if (parting && (caller.transform.position - end).sqrMagnitude < .2f) { GameplayFx.Dust(caller.transform.position, Vector3.left); gone = .3f; }
        }

        // The visit is over at once: a new day, or he has reached the bridge.
        void SeeOff() { if (!caller) return; spots.Remove(callerSpot); caller.gameObject.SetActive(false); Destroy(caller.gameObject); caller = null; }

        string CallerPlace(int clock) => S.day != callerDay || clock >= HomeVisits.Leaves ? "bridge" : toldAt >= 0 && clock >= toldAt + 12 && Farm.Of(S).plots.Values.Any(p => p.crop != null) ? "field" : "fire";

        internal void Welcome(string key)
        {
            var l = Layout; var n = GameData.Npcs[key];
            Vector3 bridge = HomeIslandLayout.TileToWorld(l.BridgeTile.x + .7f, l.BridgeTile.y + .2f), fire = HomeIslandLayout.TileToWorld(l.Campfire.x + 1.62f, l.Campfire.y + 1.25f),
                field = HomeIslandLayout.TileToWorld(l.FarmRect.x + 1.6f, l.FarmRect.y - 1.15f);
            var way = Way(bridge, fire); if (way == null) return;
            // cut the way in two where the last seven metres begin
            float left = WalksIn; int start = 0;
            for (int i = way.Count - 1; i > 0; i--)
            {
                float leg = Vector3.Distance(way[i], way[i - 1]);
                if (leg >= left) { way.Insert(i, Vector3.MoveTowards(way[i], way[i - 1], left)); start = i; break; }
                left -= leg;
            }
            TownArea.Waypoint At(Vector3 p, string place = null, float yaw = 0) => new TownArea.Waypoint(p.x / HomeIslandLayout.TileSize - .5f, -p.z / HomeIslandLayout.TileSize - .5f, place, yaw);
            var stops = way.Select((p, i) => At(p, i == 0 ? "bridge" : i == way.Count - 1 ? "fire" : null, i == way.Count - 1 ? 128 : 270)).ToList();
            if (Way(fire, field) is { } on) stops.AddRange(on.Skip(1).Select((p, i) => At(p, i == on.Count - 2 ? "field" : null, 172)));
            // Early in the day they come walking; later they have been waiting for a while.
            if (S.clock > GameTime.DayStart + 40) start = way.Count - 1;

            caller = NpcIdle.Create(key, transform, stops[start].pos);
            if (!caller) return;
            callerKey = key; callerDay = S.day; toldAt = HomeVisits.Received(S) ? S.clock : -1; parting = false; gone = 0;
            callerSpot = new Spot { kind = "npc", key = key, verb = "聊天", label = $"{n.name} · 来串门", pos = stops[start].pos };
            spots.Add(callerSpot);
            float helloAt = 0; bool May(string who, float rest) { if (parting || Time.unscaledTime < helloAt) return false; helloAt = Time.unscaledTime + rest; return true; }
            caller.Visit(callerSpot, walk, stops.ToArray(), start, CallerPlace, May, () => HomeVisits.Received(S) ? TownLines.Greeting(S, key) : HomeVisits.Hello(S, key));
            Session.Say($"{n.name}来串门了，在营火边等你");
        }

        // The shortest way over free tiles, with the corners that nobody walks taken out. Null when there is none.
        List<Vector3> Way(Vector3 from, Vector3 to)
        {
            Vector2Int a = IslandWalkMap.TileAt(from), b = IslandWalkMap.TileAt(to); var open = new Queue<Vector2Int>(); var back = new Dictionary<Vector2Int, Vector2Int> { [a] = a };
            open.Enqueue(a);
            while (open.Count > 0 && !back.ContainsKey(b))
            {
                var t = open.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    var next = t + (i == 0 ? Vector2Int.right : i == 1 ? Vector2Int.left : i == 2 ? Vector2Int.up : Vector2Int.down);
                    if (back.ContainsKey(next) || !walk.IsFree(next.x, next.y) && next != b || IsPlot(next.x, next.y)) continue;
                    back[next] = t; open.Enqueue(next);
                }
            }
            if (!back.ContainsKey(b)) return null;
            var tiles = new List<Vector3> { to }; for (var t = back[b]; t != a && t != b; t = back[t]) tiles.Add(HomeIslandLayout.TileToWorld(t.x, t.y));
            tiles.Add(from); tiles.Reverse();
            var way = new List<Vector3> { tiles[0] };
            for (int i = 0; i < tiles.Count - 1;)
            {
                int far = i + 1; for (int j = tiles.Count - 1; j > i + 1; j--) if (Clear(tiles[i], tiles[j])) { far = j; break; }
                way.Add(tiles[far]); i = far;
            }
            return way;
        }
        bool Clear(Vector3 a, Vector3 b)
        {
            var side = Vector3.Cross((b - a).normalized, Vector3.up) * .24f; float run = Vector3.Distance(a, b);
            for (float d = 0; d <= run; d += .16f)
            {
                var p = Vector3.MoveTowards(a, b, d); var t = IslandWalkMap.TileAt(p);
                if (IsPlot(t.x, t.y) || SolidBody.InProp(p, .30f) || !walk.FootFits(p) || !walk.FootFits(p + side) || !walk.FootFits(p - side)) return false;
            }
            return true;
        }
    }
}
