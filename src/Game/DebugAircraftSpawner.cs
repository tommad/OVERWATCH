using System;
using NuclearOption.Networking;
using UnityEngine;

namespace RadioChatter.Game
{
    internal static class DebugAircraftSpawner
    {
        internal static bool Allowed(Snapshot world) => world != null && world.InMission &&
            world.Mode == GameMode.SinglePlayerOrHost && world.Player.Valid &&
            !world.Player.Destroyed && !world.Player.Ejected;

        internal static bool IsAircraftFor(string character, string model)
        {
            string name = (model ?? "").ToLowerInvariant();
            return character == "solo" ? name.Contains("compass") || name.Contains("t/a-30") :
                (character == "lawnmower" || character == "papi") && (name.Contains("cricket") || name.Contains("ci-22"));
        }

        internal static bool TrySpawn(Snapshot world, string character, out uint id, out string message)
        {
            id = 0;
            message = "Enter a flyable aircraft in a single-player mission to spawn a cameo.";
            if (!Allowed(world) || global::GameManager.gameState != global::GameState.SinglePlayer ||
                !global::GameManager.GetLocalAircraft(out var aircraft) || aircraft.GetInstanceID() != world.Player.AircraftInstanceId ||
                aircraft.NetworkHQ == null || NetworkManagerNuclearOption.i == null || !NetworkManagerNuclearOption.i.Server.Active)
                return false;
            var spawner = global::Spawner.i;
            var encyclopedia = global::Encyclopedia.i;
            if (spawner == null || encyclopedia == null || encyclopedia.aircraft == null)
            {
                message = "The mission aircraft spawner is unavailable.";
                return false;
            }
            var definition = encyclopedia.aircraft.Find(item => item != null && item.unitPrefab != null && IsAircraftFor(character, item.unitName));
            if (definition == null)
            {
                message = "The character’s aircraft type is unavailable in this installation.";
                return false;
            }
            try
            {
                var rotation = Quaternion.Euler(0, aircraft.transform.eulerAngles.y, 0);
                var origin = aircraft.transform.position;
                var position = origin + rotation * new Vector3(600, 0, 1200);
                // Put the aircraft outside runway traffic and above local terrain.
                position.y = origin.y + 300;
                if (Physics.Raycast(position + Vector3.up * 4000, Vector3.down, out var surface, 8000, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    position.y = Mathf.Max(position.y, surface.point.y + 300);
                var spawned = spawner.SpawnAircraft(null, definition.unitPrefab, null, .8f, default,
                    position.ToGlobalPosition(), rotation, rotation * Vector3.forward * 100, null,
                    aircraft.NetworkHQ, "OVERWATCH Debug " + Guid.NewGuid().ToString("N"), 1, .5f);
                id = GameAdapter.PersistentId(spawned);
                if (id != 0) { message = null; return true; }
                message = "The game did not return an aircraft identity.";
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("Debug aircraft spawn failed: " + error);
                message = "The game could not spawn that aircraft. See the OVERWATCH log.";
            }
            return false;
        }
    }
}
