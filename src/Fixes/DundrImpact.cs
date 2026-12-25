using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace GapCloser.Fixes
{
    // logs and creatures thrown by Dundr hit like a flying log: a thrown log crashes with its full damage, a thrown creature deals a
    // log's crash damage to what it hits. a Dundr bolt is lightning from elemental magic with a big push (210 a bolt), seen where the
    // hit lands (the log's or creature's owner), and the throw lasts a few seconds
    internal static class DundrImpact
    {
        private const string Name = "DundrImpact";
        // the code of ImpactEffect.OnCollisionEnter on Valheim 1.0.30 and 1.0.31 (CodeCheck)
        private static readonly string[] CheckedCode = { "2A016D1D" };
        private const float MinPush = 150f, ThrownSeconds = 3f, MinSpeed = 2f, FullSpeed = 5f;
        // a fir log's own crash damage at full speed, also dealt by a thrown creature
        private const float LogBlunt = 50f, LogChop = 30f;
        private static ConfigEntry<float> _damage;

        public static void Apply(Harmony harmony, ConfigFile config)
        {
            var enabled = config.Bind(Sections.Options, Name, true,
                "Logs and creatures thrown by Dundr hit like flying logs.");
            _damage = config.Bind(Sections.Options, Name + "Damage", 1f,
                new ConfigDescription("Damage of Dundr-thrown logs and creatures, 1 is a log's own.", new AcceptableValueRange<float>(0.1f, 10f)));
            if (!enabled.Value || !Plugin.GameMatches(Name)) return;
            var crash = AccessTools.Method(typeof(ImpactEffect), "OnCollisionEnter");
            if (!Plugin.CodeMatches(Name, crash, CheckedCode)) return;
            harmony.Patch(crash,
                prefix: new HarmonyMethod(AccessTools.Method(typeof(DundrImpact), nameof(CrashBefore))),
                finalizer: new HarmonyMethod(AccessTools.Method(typeof(DundrImpact), nameof(CrashAfter))));
            harmony.Patch(AccessTools.Method(typeof(TreeLog), "RPC_Damage"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(DundrImpact), nameof(LogHit))));
            harmony.Patch(AccessTools.Method(typeof(Character), "RPC_Damage"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(DundrImpact), nameof(CreatureHit))));
            Plugin.Log.LogInfo($"{Name}: on");
        }

        private static bool FromDundr(HitData hit) =>
            hit != null && hit.m_skill == Skills.SkillType.ElementalMagic && hit.m_damage.m_lightning > 0f && hit.m_pushForce >= MinPush;

        private static void LogHit(TreeLog __instance, HitData hit)
        {
            var view = __instance.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.IsOwner() && FromDundr(hit)) Thrown.Mark(__instance.gameObject, hit.m_attacker, false);
        }

        private static void CreatureHit(Character __instance, HitData hit)
        {
            if (__instance != null && __instance.IsOwner() && !__instance.IsDead() && FromDundr(hit)) Thrown.Mark(__instance.gameObject, hit.m_attacker, true);
        }

        // a thrown log crashes with its full damage from MinSpeed on, its own values come back after the call
        private static void CrashBefore(ImpactEffect __instance, out Saved __state)
        {
            __state = null;
            if (!Thrown.IsThrown(__instance.gameObject)) return;
            __state = new Saved { Min = __instance.m_minVelocity, Max = __instance.m_maxVelocity, Damages = __instance.m_damages, Players = __instance.m_damagePlayers };
            __instance.m_minVelocity = MinSpeed;
            __instance.m_maxVelocity = FullSpeed;
            var damages = __instance.m_damages.Clone();
            damages.Modify(_damage.Value);
            __instance.m_damages = damages;
            __instance.m_damagePlayers = true;
        }

        private static void CrashAfter(ImpactEffect __instance, Saved __state)
        {
            if (__state == null) return;
            __instance.m_minVelocity = __state.Min;
            __instance.m_maxVelocity = __state.Max;
            __instance.m_damages = __state.Damages;
            __instance.m_damagePlayers = __state.Players;
        }

        private sealed class Saved
        {
            internal float Min, Max;
            internal HitData.DamageTypes Damages;
            internal bool Players;
        }

        // a log or creature thrown by Dundr; a thrown creature deals a log's crash damage to each thing it hits, once a throw
        private sealed class Thrown : MonoBehaviour
        {
            private float _until;
            private ZDOID _attacker;
            private bool _creature;
            private readonly HashSet<IDestructible> _hit = new HashSet<IDestructible>();

            internal static void Mark(GameObject target, ZDOID attacker, bool creature)
            {
                var thrown = target.GetComponent<Thrown>() ?? target.AddComponent<Thrown>();
                thrown._until = Time.time + ThrownSeconds;
                thrown._attacker = attacker;
                thrown._creature = creature;
                thrown._hit.Clear();
            }

            internal static bool IsThrown(GameObject target)
            {
                var thrown = target != null ? target.GetComponent<Thrown>() : null;
                return thrown != null && Time.time < thrown._until;
            }

            private void OnCollisionEnter(Collision collision)
            {
                if (!_creature || Time.time >= _until) return;
                try
                {
                    float speed = collision.relativeVelocity.magnitude;
                    if (speed < MinSpeed) return;
                    var other = Projectile.FindHitObject(collision.collider);
                    if (other == null || other == gameObject) return;
                    var target = other.GetComponent<IDestructible>();
                    if (target == null || !_hit.Add(target)) return;
                    float scale = Mathf.InverseLerp(MinSpeed, FullSpeed, speed) * _damage.Value;
                    var hit = new HitData
                    {
                        m_point = collision.contactCount > 0 ? collision.GetContact(0).point : other.transform.position,
                        m_dir = (other.transform.position - transform.position).normalized,
                        m_hitType = HitData.HitType.Impact,
                        m_toolTier = 2,
                        m_attacker = _attacker,
                    };
                    hit.m_damage.m_blunt = LogBlunt * scale;
                    hit.m_damage.m_chop = LogChop * scale;
                    target.Damage(hit);
                }
                catch (Exception error) { Plugin.Log.LogWarning($"{Name}: a crash was skipped: {error.Message}"); }
            }
        }
    }
}
