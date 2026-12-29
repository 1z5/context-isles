using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Diagnostic metadata tag attached to spawned strike connection VFX roots so PlayMode tests
    /// can strictly assert origin-to-impact spatial coverage and zero hit VFX on whiffs.
    /// </summary>
    public sealed class CombatStrikeVfxMarker : MonoBehaviour
    {
        public Vector3 Origin { get; private set; }
        public Vector3 ImpactPoint { get; private set; }
        public bool IsHit { get; private set; }
        public string CharacterId { get; private set; }
        public int ComboStep { get; private set; }

        public void Init(Vector3 origin, Vector3 impactPoint, bool isHit, string characterId, int comboStep)
        {
            Origin = origin;
            ImpactPoint = impactPoint;
            IsHit = isHit;
            CharacterId = characterId;
            ComboStep = comboStep;
        }
    }

    /// <summary>
    /// M3.10a hit-connection VFX factory:
    /// - DeepSeek: curved flowing-liquid hydro stream (ContextIsles/HydroStreamVfx) + trailing water droplets
    ///   + hollow broken splash crown + layered droplets + Combo 3 whale-tail surging wave crests.
    /// - Claude: crisp Option C single flying golden crescent from real BladeTip at mid-range (>2.05m surface dist),
    ///   clean close-range contact sparks & short blade trail, zero straight beams.
    /// - Whiffs: subtle air-streak / palm mist ONLY (zero target beams, zero flying crescents, zero hit sparks).
    /// </summary>
    public static class CombatStrikeVfx
    {
        private static Mesh _taperedSparkDartMesh;

        public static FlyingSwordCrescent SpawnClaudeFlyingCrescent(Vector3 launchOrigin, Vector3 impactPoint, int comboStep)
        {
            var root = new GameObject($"VFX_ClaudeFlyingCrescent_C{comboStep}");
            root.transform.position = launchOrigin;

            StylizedVisualLibrarySO lib = StylizedVisualLibrarySO.Active;
            Mesh arcMesh = lib != null ? lib.SlashArcMesh : null;
            Shader slashShader = (lib != null && lib.AnimeSlashShader != null)
                ? lib.AnimeSlashShader
                : Shader.Find("ContextIsles/AnimeSlashVfx");

            Color coreCol = comboStep == 3
                ? new Color(2.85f, 2.30f, 1.10f, 1.0f)
                : new Color(2.55f, 2.12f, 1.02f, 1.0f);
            Color trailCol = comboStep == 3
                ? new Color(2.15f, 1.12f, 0.22f, 0.94f)
                : new Color(1.92f, 1.02f, 0.22f, 0.90f);

            Material mat;
            if (slashShader != null)
            {
                mat = new Material(slashShader);
                mat.SetColor("_CoreColor", coreCol);
                mat.SetColor("_TrailColor", trailCol);
                mat.SetFloat("_SweepSpeed", 8.5f);
                mat.SetFloat("_AlphaScale", 1.08f);
            }
            else
            {
                mat = CombatVfxPrimitives.CreateUrpTransparentMaterial(new Color(1.0f, 0.82f, 0.34f, 0.92f));
            }

            if (arcMesh != null)
            {
                var meshGo = new GameObject("CrescentMesh");
                meshGo.transform.SetParent(root.transform, false);
                // SlashArc_Mesh bows toward local -Z (apex -2.65, tips -0.23); rotate 180 deg Y and center ribbon on pivot.
                meshGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                meshGo.transform.localPosition = new Vector3(0f, 0f, -2.15f);
                meshGo.AddComponent<MeshFilter>().sharedMesh = arcMesh;
                MeshRenderer mr = meshGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            else
            {
                GameObject fb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fb.name = "CrescentFallback";
                CombatVfxPrimitives.DestroyCollider(fb);
                fb.transform.SetParent(root.transform, false);
                fb.transform.localScale = new Vector3(4.2f, 0.16f, 0.95f);
                Renderer r = fb.GetComponent<Renderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            float startScale = comboStep == 3 ? 0.20f : 0.165f;
            float endScale = comboStep == 3 ? 0.28f : 0.23f;
            float rollDeg = comboStep == 1 ? 70f : (comboStep == 2 ? -70f : 86f);

            FlyingSwordCrescent crescent = root.AddComponent<FlyingSwordCrescent>();
            crescent.Init(launchOrigin, impactPoint, comboStep, mat, startScale, endScale, rollDeg);
            return crescent;
        }

        public static void SpawnHydroStreamStrike(Vector3 origin, Vector3 impactPoint, int comboStep)
        {
            var root = new GameObject($"VFX_HydroStrike_C{comboStep}");
            root.transform.position = origin;
            root.AddComponent<CombatStrikeVfxMarker>().Init(origin, impactPoint, true, CharacterIds.DeepSeek, comboStep);

            Vector3 dir = impactPoint - origin;
            float dist = Mathf.Max(0.25f, dir.magnitude);
            Vector3 fwd = dir / dist;
            Vector3 side = Vector3.Cross(Vector3.up, fwd).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;

            float arcSign = comboStep == 1 ? -0.78f : (comboStep == 2 ? 0.78f : 0f);
            float duration = comboStep == 3 ? 0.24f : 0.19f;
            float baseWidth = comboStep == 3 ? 0.34f : 0.24f;
            // Offset visual contact outward along -fwd so the stream & hollow splash crown sit cleanly in front of opaque target surfaces.
            Vector3 visualImpact = impactPoint - fwd * 0.36f;
            Vector3 midCtrl = (origin + visualImpact) * 0.5f + side * arcSign + Vector3.up * (comboStep == 3 ? 0.38f : 0.26f);

            SpawnHydroFlowLine(root.transform, origin, midCtrl, visualImpact, baseWidth, duration, isFoamCore: false);
            // Offset slim foam tendril slightly along the curve so it adds liquid swirl without washing out sapphire troughs.
            Vector3 foamCtrl = midCtrl + side * (arcSign >= 0f ? -0.18f : 0.18f) + Vector3.up * 0.14f;
            SpawnHydroFlowLine(
                root.transform, origin, foamCtrl, visualImpact,
                baseWidth * 0.34f, duration * 0.85f, isFoamCore: true);

            if (comboStep == 3)
            {
                Vector3 helixCtrl = (origin + visualImpact) * 0.5f - side * 0.82f + Vector3.up * 0.48f;
                SpawnHydroFlowLine(root.transform, origin, helixCtrl, visualImpact, 0.20f, duration, isFoamCore: false);
            }

            // Visible trailing water droplets shed outward along the curved liquid jet.
            SpawnStreamTrailingDroplets(origin, midCtrl, visualImpact, side, comboStep == 3 ? 11 : 7, comboStep == 3 ? 1.25f : 1.0f);

            // Hollow broken splash crown + layered outward droplets (NO circular HydroSpearhead blob at impact).
            SpawnHydroSplash(impactPoint, -fwd, comboStep == 3 ? 13 : 9, comboStep == 3 ? 1.32f : 1.02f, isComboFinisher: comboStep == 3);
            Object.Destroy(root, duration + 0.35f);
        }

        public static void SpawnHydroWhiffMist(Vector3 origin, Vector3 forward, int comboStep)
        {
            var root = new GameObject($"VFX_HydroWhiff_C{comboStep}");
            root.transform.position = origin + forward.normalized * 0.45f;
            root.AddComponent<CombatStrikeVfxMarker>().Init(origin, origin + forward.normalized * 1.1f, false, CharacterIds.DeepSeek, comboStep);

            GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            CombatVfxPrimitives.DestroyCollider(puff);
            puff.transform.SetParent(root.transform, false);
            puff.transform.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);
            Vector3 startScale = new Vector3(0.28f, 0.04f, 0.28f);
            puff.transform.localScale = startScale;
            Material mat = CombatVfxPrimitives.CreateUrpTransparentMaterial(new Color(0.45f, 0.86f, 1.0f, 0.26f));
            puff.GetComponent<Renderer>().sharedMaterial = mat;
            puff.AddComponent<TransientScaleFade>().Init(
                mat, startScale, new Vector3(0.95f, 0.02f, 0.95f), 0.14f);
            Object.Destroy(root, 0.28f);
        }

        public static void SpawnMeleeHitContactVfx(
            Vector3 weaponOrigin,
            Vector3 impactPoint,
            Vector3 forward,
            int comboStep,
            bool isExtendedSwordWave,
            bool hasFlyingCrescentImpact = false)
        {
            var root = new GameObject($"VFX_MeleeHit_C{comboStep}");
            root.transform.position = impactPoint;
            root.AddComponent<CombatStrikeVfxMarker>().Init(weaponOrigin, impactPoint, true, CharacterIds.Claude, comboStep);

            Vector3 fwd = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            float scale = comboStep == 3 ? 1.42f : (comboStep == 2 ? 1.12f : 1.0f);
            Color goldCore = new Color(1.0f, 0.94f, 0.65f, 1f);
            Color amberEdge = new Color(1.0f, 0.56f, 0.18f, 1f);

            // Crisp directional tapered spark darts + warm amber rim right on target surface (zero blocky cubes/beams).
            SpawnContactSparks(root.transform, impactPoint, -fwd, comboStep, goldCore, amberEdge, scale, comboStep == 3 ? 0.21f : 0.145f);

            if (!isExtendedSwordWave)
            {
                // Close range: crisp local impact slash + Combo 3 cross emphasis alongside Claude's blade-tip trail.
                float roll = comboStep == 1 ? -24f : (comboStep == 2 ? 32f : 0f);
                Quaternion arcRot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
                CombatVfxPrimitives.SpawnSlashArc(impactPoint, arcRot, amberEdge, 2.0f * scale, comboStep == 3 ? 0.20f : 0.14f);
                if (comboStep == 3)
                {
                    Quaternion crossRot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, 90f);
                    CombatVfxPrimitives.SpawnSlashArc(impactPoint, crossRot, goldCore, 2.35f, 0.20f);
                }
            }
            else
            {
                // Mid-range Option C: flying crescent arrived at impactPoint; only spawn fallback arrival arc if skipped,
                // or subtle cross-flash emphasis on Combo 3.
                if (!hasFlyingCrescentImpact)
                {
                    FlyingSwordCrescent fallback = SpawnClaudeFlyingCrescent(impactPoint - fwd * 0.35f, impactPoint, comboStep);
                    fallback.CompleteImpact(impactPoint);
                }
                else if (comboStep == 3)
                {
                    Quaternion crossRot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, 90f);
                    CombatVfxPrimitives.SpawnSlashArc(impactPoint, crossRot, goldCore, 1.95f, 0.16f);
                }
            }

            Object.Destroy(root, 0.36f);
        }

        public static void SpawnMeleeWhiffSlash(Vector3 weaponOrigin, Quaternion rot, int comboStep)
        {
            var root = new GameObject($"VFX_MeleeWhiff_C{comboStep}");
            root.transform.position = weaponOrigin;
            root.AddComponent<CombatStrikeVfxMarker>().Init(weaponOrigin, weaponOrigin + rot * Vector3.forward * 0.8f, false, CharacterIds.Claude, comboStep);

            // Keep Claude's real sword-tip WeaponBladeTrail as the sole clean motion cue (zero floating mid-air arc or hit sparks).
            Object.Destroy(root, 0.25f);
        }

        public static void SpawnHydroSplash(
            Vector3 impactPoint,
            Vector3 surfaceNormal,
            int dropletCount,
            float scale = 1.0f,
            bool isComboFinisher = false)
        {
            Vector3 nrm = surfaceNormal.sqrMagnitude > 0.01f ? surfaceNormal.normalized : Vector3.up;
            Vector3 right = Vector3.Cross(Vector3.up, nrm).normalized;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            Vector3 up = Vector3.Cross(nrm, right).normalized;

            // Offset outward along surfaceNormal so the hollow broken ring & droplets sit cleanly in front of BossCore/enemy meshes.
            Vector3 splashCenter = impactPoint + nrm * (0.38f * Mathf.Clamp(scale, 0.85f, 1.35f));

            // Hollow broken splash crown (arched curved crescent segments with open center — NO solid cylinder disc).
            var crownRoot = new GameObject("VFX_HydroSplashRing");
            crownRoot.transform.position = splashCenter;
            crownRoot.AddComponent<HydroSplashCrown>().Init(splashCenter, nrm, right, up, scale, isComboFinisher);

            // Layered outward-spraying water droplets (inner forward spray + outer gravity-arced droplets).
            for (int i = 0; i < dropletCount; i++)
            {
                bool innerLayer = (i % 2) == 0;
                float ang = (i / (float)Mathf.Max(1, dropletCount)) * Mathf.PI * 2f + (innerLayer ? 0.15f : 0.48f);
                float radialAmp = innerLayer ? 0.88f : 1.24f;
                float normalAmp = innerLayer ? 0.82f : 0.38f;
                float liftAmp = innerLayer ? 0.20f : 0.36f;
                Vector3 radial = right * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                Vector3 burstDir = (nrm * normalAmp + radial * radialAmp + Vector3.up * liftAmp).normalized;

                GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                drop.name = "HydroDroplet";
                CombatVfxPrimitives.DestroyCollider(drop);
                Vector3 spawnPos = splashCenter + radial * (innerLayer ? 0.28f * scale : 0.42f * scale) + nrm * (innerLayer ? 0.10f : 0.04f);
                drop.transform.position = spawnPos;
                drop.transform.rotation = Quaternion.LookRotation(burstDir, Vector3.up);
                float baseR = (innerLayer ? 0.092f : 0.068f) * scale * (1f + (i % 3) * 0.14f);
                drop.transform.localScale = new Vector3(baseR, baseR, baseR * 2.2f);

                Color dropCol = innerLayer
                    ? new Color(0.90f, 0.99f, 1.0f, 0.96f)
                    : new Color(0.14f, 0.68f, 1.0f, 0.92f);
                Material mat = CombatVfxPrimitives.CreateUrpTransparentMaterial(dropCol);
                drop.GetComponent<Renderer>().sharedMaterial = mat;
                float speed = (innerLayer ? 5.0f : 3.8f) * scale;
                float life = (isComboFinisher ? 0.25f : 0.19f) + (i % 3) * 0.02f;
                drop.AddComponent<TransientBurstMotion>().Init(mat, spawnPos, burstDir * speed, life, innerLayer ? -10f : -14f);
            }
        }

        private static void SpawnStreamTrailingDroplets(
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 side, int count, float scale)
        {
            for (int i = 0; i < count; i++)
            {
                float t = Mathf.Lerp(0.14f, 0.88f, (i + 0.5f) / count);
                float omt = 1f - t;
                Vector3 pos = omt * omt * p0 + 2f * omt * t * p1 + t * t * p2;
                float sign = (i % 2 == 0) ? 1f : -1f;
                Vector3 lateralOffset = side * (sign * (0.12f + (i % 3) * 0.06f)) + Vector3.up * (((i % 3) - 1) * 0.08f);
                pos += lateralOffset;
                Vector3 vel = side * (sign * (1.25f + (i % 3) * 0.55f)) + Vector3.up * (0.85f + (i % 2) * 0.65f);

                GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                drop.name = "HydroStreamDroplet";
                CombatVfxPrimitives.DestroyCollider(drop);
                drop.transform.position = pos;
                drop.transform.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up);
                float r = (0.068f + (i % 2) * 0.024f) * scale;
                drop.transform.localScale = new Vector3(r, r, r * 1.85f);
                Material mat = CombatVfxPrimitives.CreateUrpTransparentMaterial(
                    (i % 2 == 0) ? new Color(0.90f, 0.99f, 1.0f, 0.92f) : new Color(0.18f, 0.74f, 1.0f, 0.88f));
                drop.GetComponent<Renderer>().sharedMaterial = mat;
                drop.AddComponent<TransientBurstMotion>().Init(mat, pos, vel, 0.19f + (i % 3) * 0.025f, -10.5f);
            }
        }

        private static void SpawnContactSparks(
            Transform parent,
            Vector3 impactPoint,
            Vector3 surfaceNormal,
            int comboStep,
            Color coreCol,
            Color edgeCol,
            float scale,
            float duration)
        {
            Vector3 nrm = surfaceNormal.sqrMagnitude > 0.01f ? surfaceNormal.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, nrm).normalized;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            Vector3 up = Vector3.Cross(nrm, right).normalized;
            Vector3 sparkPos = impactPoint + nrm * 0.30f;

            Mesh dartMesh = GetTaperedSparkDartMesh();
            Color warmRim = new Color(1.0f, 0.38f, 0.05f, 0.94f);
            Color brightCore = new Color(1.0f, 0.96f, 0.80f, 0.98f);

            // Restrained tight starburst core (never obscures blade or reads as a big round yellow ball).
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flash.name = "HitFlashCore";
            CombatVfxPrimitives.DestroyCollider(flash);
            flash.transform.SetParent(parent, false);
            flash.transform.position = sparkPos;
            Vector3 flashStart = Vector3.one * (0.20f * scale);
            flash.transform.localScale = flashStart;
            Renderer flashRenderer = flash.GetComponent<Renderer>();
            flashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            flashRenderer.receiveShadows = false;
            Material flashMat = CombatVfxPrimitives.CreateUrpTransparentMaterial(brightCore);
            flashMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 3;
            flashRenderer.sharedMaterial = flashMat;
            flash.AddComponent<TransientScaleFade>().Init(flashMat, flashStart, Vector3.one * 0.02f, duration * 0.42f);

            // Asymmetric tapered anime impact darts aligned to the combo slash plane with a warm amber outer rim
            // so the strike center remains crisp even during Boss white hit-flash frames.
            float primaryDeg = comboStep == 1 ? 34f : (comboStep == 2 ? -38f : 12f);
            float[] dartAngles = comboStep == 3
                ? new[] { primaryDeg, primaryDeg + 180f, primaryDeg + 84f, primaryDeg - 94f, primaryDeg + 42f, primaryDeg - 138f }
                : new[] { primaryDeg, primaryDeg + 180f, primaryDeg + 82f, primaryDeg - 96f };
            float[] dartLengths = comboStep == 3
                ? new[] { 1.18f, 0.82f, 0.78f, 0.58f, 0.68f, 0.52f }
                : new[] { 1.06f, 0.70f, 0.60f, 0.44f };
            float[] dartWidths = comboStep == 3
                ? new[] { 0.86f, 0.70f, 0.66f, 0.52f, 0.54f, 0.46f }
                : new[] { 0.80f, 0.62f, 0.54f, 0.44f };

            for (int i = 0; i < dartAngles.Length; i++)
            {
                float rad = dartAngles[i] * Mathf.Deg2Rad;
                Vector3 dir = (right * Mathf.Cos(rad) + up * Mathf.Sin(rad) + nrm * 0.14f).normalized;
                Quaternion rot = Quaternion.LookRotation(dir, nrm);
                float len = dartLengths[i] * scale;
                float wid = dartWidths[i] * scale;

                // Warm amber-orange outer rim dart (sorted cleanly behind core for crisp rim on white Boss flash).
                SpawnTaperedDart(
                    parent, $"HitSparkRim_{i}", dartMesh, sparkPos - nrm * 0.015f, rot, warmRim,
                    new Vector3(wid * 1.38f, wid * 0.95f, len * 1.10f),
                    new Vector3(wid * 0.16f, wid * 0.14f, len * 1.56f),
                    duration, (int)UnityEngine.Rendering.RenderQueue.Transparent + 1);
                // Bright pale-gold inner cutting dart.
                SpawnTaperedDart(
                    parent, $"HitSparkCore_{i}", dartMesh, sparkPos + nrm * 0.015f, rot, brightCore,
                    new Vector3(wid * 0.72f, wid * 0.62f, len * 0.94f),
                    new Vector3(wid * 0.08f, wid * 0.08f, len * 1.34f),
                    duration * 0.86f, (int)UnityEngine.Rendering.RenderQueue.Transparent + 2);
            }

            // Directional flying needle spark shards radiating outward along the slash plane.
            int microCount = comboStep == 3 ? 7 : 5;
            for (int m = 0; m < microCount; m++)
            {
                float offsetDeg = (m - (microCount - 1) * 0.5f) * 28f + ((m % 2 == 0) ? 0f : 180f);
                float rad = (primaryDeg + offsetDeg) * Mathf.Deg2Rad;
                Vector3 radial = right * Mathf.Cos(rad) + up * Mathf.Sin(rad);
                Vector3 burstDir = (radial * 0.94f + nrm * (0.34f + (m % 2) * 0.22f)).normalized;

                var shard = new GameObject($"HitSparkNeedle_{m}");
                shard.transform.position = sparkPos + radial * (0.14f * scale);
                shard.transform.rotation = Quaternion.LookRotation(burstDir, Vector3.up);
                float needleLen = (0.30f + (m % 3) * 0.09f) * scale;
                float needleWid = (0.24f + (m % 2) * 0.08f) * scale;
                shard.transform.localScale = new Vector3(needleWid, needleWid * 0.8f, needleLen);
                shard.AddComponent<MeshFilter>().sharedMesh = dartMesh;
                MeshRenderer mr = shard.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                Material mat = CombatVfxPrimitives.CreateUrpTransparentMaterial(m % 2 == 0 ? coreCol : edgeCol);
                mr.sharedMaterial = mat;
                float speed = (5.4f + (m % 3) * 1.4f) * scale;
                shard.AddComponent<TransientBurstMotion>().Init(mat, shard.transform.position, burstDir * speed, duration * 1.05f, -6.5f);
            }
        }

        private static void SpawnTaperedDart(
            Transform parent,
            string name,
            Mesh mesh,
            Vector3 pos,
            Quaternion rot,
            Color color,
            Vector3 startScale,
            Vector3 endScale,
            float duration,
            int renderQueue)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = startScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Material mat = CombatVfxPrimitives.CreateUrpTransparentMaterial(color);
            mat.renderQueue = renderQueue;
            mr.sharedMaterial = mat;
            go.AddComponent<TransientScaleFade>().Init(mat, startScale, endScale, duration);
        }

        private static Mesh GetTaperedSparkDartMesh()
        {
            if (_taperedSparkDartMesh != null) return _taperedSparkDartMesh;

            var mesh = new Mesh { name = "ProceduralTaperedSparkDart" };
            mesh.hideFlags = HideFlags.HideAndDontSave;
            // Razor-tapered 3D diamond dart pointing along +Z (tail -0.14, shoulder +0.16, needle tip +1.0).
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, -0.14f),
                new Vector3(0.11f, 0f, 0.16f),
                new Vector3(0f, 0.055f, 0.16f),
                new Vector3(-0.11f, 0f, 0.16f),
                new Vector3(0f, -0.055f, 0.16f),
                new Vector3(0f, 0f, 1.00f)
            };
            mesh.triangles = new[]
            {
                5, 1, 2,
                5, 2, 3,
                5, 3, 4,
                5, 4, 1,
                0, 2, 1,
                0, 3, 2,
                0, 4, 3,
                0, 1, 4
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _taperedSparkDartMesh = mesh;
            return _taperedSparkDartMesh;
        }

        private static void SpawnHydroFlowLine(
            Transform parent, Vector3 p0, Vector3 p1, Vector3 p2, float width, float duration, bool isFoamCore)
        {
            var go = new GameObject(isFoamCore ? "HydroStreamFoam" : "HydroStreamLiquid");
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 18;
            lr.numCapVertices = 4;
            lr.textureMode = LineTextureMode.Stretch;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;

            Material mat = CreateHydroStreamMaterial(isFoamCore, out bool usesHydroShader);
            lr.sharedMaterial = mat;
            lr.startWidth = width * 0.52f;
            lr.endWidth = width * 1.12f;

            Color tailColor = usesHydroShader
                ? (isFoamCore ? new Color(0.88f, 0.98f, 1.0f, 0.85f) : new Color(0.78f, 0.94f, 1.0f, 0.92f))
                : (isFoamCore ? new Color(0.32f, 0.86f, 1.0f, 0.88f) : new Color(0.06f, 0.46f, 0.98f, 0.90f));
            Color headColor = usesHydroShader
                ? new Color(1.0f, 1.0f, 1.0f, 1.0f)
                : (isFoamCore ? new Color(0.95f, 1.0f, 1.0f, 0.96f) : new Color(0.45f, 0.92f, 1.0f, 0.96f));
            lr.startColor = tailColor;
            lr.endColor = headColor;

            Vector3[] pts = new Vector3[18];
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i / (float)(pts.Length - 1);
                float omt = 1f - t;
                pts[i] = omt * omt * p0 + 2f * omt * t * p1 + t * t * p2;
            }

            lr.SetPositions(pts);
            go.AddComponent<TransientRetractLine>().Init(lr, mat, pts, width, duration, headColor, tailColor);
        }

        internal static Material CreateHydroStreamMaterial(bool isFoamCore, out bool usesHydroShader)
        {
            StylizedVisualLibrarySO lib = StylizedVisualLibrarySO.Active;
            Shader hydroShader = (lib != null && lib.HydroStreamShader != null)
                ? lib.HydroStreamShader
                : Shader.Find("ContextIsles/HydroStreamVfx");
            if (hydroShader != null)
            {
                usesHydroShader = true;
                Material mat = new Material(hydroShader);
                if (isFoamCore)
                {
                    mat.SetColor("_CoreColor", new Color(0.86f, 0.99f, 1.0f, 0.98f));
                    mat.SetColor("_EdgeColor", new Color(0.24f, 0.78f, 1.0f, 0.90f));
                    mat.SetColor("_FoamColor", new Color(1.0f, 1.0f, 1.0f, 1.0f));
                    mat.SetFloat("_FlowSpeed", 11.5f);
                    mat.SetFloat("_NoiseScale", 22.0f);
                    mat.SetFloat("_AlphaScale", 1.15f);
                }
                else
                {
                    mat.SetColor("_CoreColor", new Color(0.32f, 0.88f, 1.0f, 0.96f));
                    mat.SetColor("_EdgeColor", new Color(0.02f, 0.26f, 0.88f, 0.94f));
                    mat.SetColor("_FoamColor", new Color(1.0f, 1.0f, 1.0f, 1.0f));
                    mat.SetFloat("_FlowSpeed", 8.8f);
                    mat.SetFloat("_NoiseScale", 18.0f);
                    mat.SetFloat("_AlphaScale", 1.25f);
                }

                return mat;
            }

            usesHydroShader = false;
            return CombatVfxPrimitives.CreateUrpTransparentMaterial(
                isFoamCore ? new Color(0.92f, 0.99f, 1.0f, 0.90f) : new Color(0.32f, 0.86f, 1.0f, 0.86f));
        }
    }

    /// <summary>
    /// Option C single flying golden crescent launched from Claude's real BladeTip during the final ~3 frames
    /// of mid-range windup and synchronized directly to strike resolution (zero premature damage or audio).
    /// </summary>
    public sealed class FlyingSwordCrescent : MonoBehaviour
    {
        private const float ImpactFadeDuration = 0.055f;
        private const float OrphanMaxAgeSeconds = 0.25f;

        private Material _ownedMat;
        private float _startScale;
        private float _endScale;
        private float _rollDegrees;
        private float _unimpactedAge;
        private float _fadeElapsed;
        private bool _cancelled;

        public int ComboStep { get; private set; }
        public float FlightProgress { get; private set; }
        public bool HasImpacted { get; private set; }
        public Vector3 LaunchOrigin { get; private set; }
        public Vector3 TargetImpactPoint { get; private set; }

        public void Init(
            Vector3 launchOrigin,
            Vector3 targetImpactPoint,
            int comboStep,
            Material ownedMat,
            float startScale,
            float endScale,
            float rollDegrees)
        {
            LaunchOrigin = launchOrigin;
            TargetImpactPoint = targetImpactPoint;
            ComboStep = comboStep;
            _ownedMat = ownedMat;
            _startScale = startScale;
            _endScale = endScale;
            _rollDegrees = rollDegrees;
            UpdateFlight(0f, targetImpactPoint);
        }

        public void UpdateFlight(float progress, Vector3 updatedImpactPoint)
        {
            if (_cancelled || HasImpacted) return;
            TargetImpactPoint = updatedImpactPoint;
            FlightProgress = Mathf.Clamp01(progress);

            Vector3 delta = TargetImpactPoint - LaunchOrigin;
            Vector3 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : transform.forward;
            float eased = Mathf.Lerp(FlightProgress, 1f - (1f - FlightProgress) * (1f - FlightProgress), 0.14f);
            transform.position = Vector3.Lerp(LaunchOrigin, TargetImpactPoint, eased);
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0f, 0f, _rollDegrees);

            float s = Mathf.Lerp(_startScale, _endScale, FlightProgress);
            transform.localScale = new Vector3(s, s, s * 1.12f);
        }

        public void CompleteImpact(Vector3 impactPoint)
        {
            if (_cancelled || HasImpacted) return;
            UpdateFlight(1f, impactPoint);
            HasImpacted = true;
            _fadeElapsed = 0f;
        }

        public void CancelImmediate()
        {
            if (_cancelled) return;
            _cancelled = true;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void Update()
        {
            if (_cancelled) return;
            if (!HasImpacted)
            {
                _unimpactedAge += Time.deltaTime;
                if (_unimpactedAge >= OrphanMaxAgeSeconds) CancelImmediate();
                return;
            }

            _fadeElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_fadeElapsed / ImpactFadeDuration);
            float s = _endScale * Mathf.Lerp(1.04f, 1.20f, t);
            transform.localScale = new Vector3(s, s, s * 1.12f);

            if (_ownedMat != null)
            {
                if (_ownedMat.HasProperty("_AlphaScale")) _ownedMat.SetFloat("_AlphaScale", (1f - t) * 1.05f);
                else if (_ownedMat.HasProperty("_BaseColor"))
                {
                    Color c = _ownedMat.GetColor("_BaseColor");
                    c.a = (1f - t) * 0.92f;
                    _ownedMat.SetColor("_BaseColor", c);
                }
            }

            if (_fadeElapsed >= ImpactFadeDuration) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_ownedMat != null) Destroy(_ownedMat);
        }
    }

    /// <summary>
    /// Hollow broken liquid splash crown (open center, expanding tapered ring segments) with optional
    /// Combo 3 twin upturned whale-tail / surging wave crest arcs.
    /// </summary>
    public sealed class HydroSplashCrown : MonoBehaviour
    {
        private LineRenderer[] _arcSegments;
        private float[] _startAngles;
        private float[] _arcSpans;
        private LineRenderer[] _crestArcs;
        private Material _ringMat;
        private Material _crestMat;

        private Vector3 _center;
        private Vector3 _normal;
        private Vector3 _right;
        private Vector3 _up;
        private float _scale;
        private float _duration;
        private float _elapsed;
        private bool _isFinisher;

        public void Init(Vector3 center, Vector3 normal, Vector3 right, Vector3 up, float scale, bool isFinisher)
        {
            _center = center;
            _normal = normal;
            _right = right;
            _up = up;
            _scale = scale;
            _isFinisher = isFinisher;
            _duration = isFinisher ? 0.26f : 0.195f;

            _ringMat = CombatStrikeVfx.CreateHydroStreamMaterial(isFoamCore: false, out _);
            if (_ringMat.HasProperty("_AlphaScale")) _ringMat.SetFloat("_AlphaScale", 1.45f);
            if (_ringMat.HasProperty("_NoiseScale")) _ringMat.SetFloat("_NoiseScale", 10.0f);
            int count = isFinisher ? 5 : 4;
            _arcSegments = new LineRenderer[count];
            _startAngles = new float[count];
            _arcSpans = new float[count];

            AnimationCurve taperCurve = new AnimationCurve(
                new Keyframe(0f, 0.18f), new Keyframe(0.5f, 1.0f), new Keyframe(1f, 0.18f));
            float sector = (Mathf.PI * 2f) / count;
            for (int i = 0; i < count; i++)
            {
                _startAngles[i] = i * sector + 0.20f + (i % 2) * 0.14f;
                _arcSpans[i] = sector * (isFinisher ? 0.62f : 0.54f);
                _arcSegments[i] = CreateArcLine($"SplashArc_{i}", 9, _ringMat, taperCurve);
            }

            if (isFinisher)
            {
                _crestMat = CombatStrikeVfx.CreateHydroStreamMaterial(isFoamCore: true, out _);
                if (_crestMat.HasProperty("_AlphaScale")) _crestMat.SetFloat("_AlphaScale", 1.45f);
                _crestArcs = new LineRenderer[2];
                for (int c = 0; c < 2; c++)
                {
                    _crestArcs[c] = CreateArcLine($"WhaleWaveCrest_{c}", 11, _crestMat, taperCurve);
                }
            }

            UpdateGeometry(0f);
        }

        private LineRenderer CreateArcLine(string name, int points, Material mat, AnimationCurve widthCurve)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = points;
            lr.numCapVertices = 2;
            lr.textureMode = LineTextureMode.Stretch;
            lr.widthCurve = widthCurve;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = mat;
            return lr;
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            float frac = Mathf.Clamp01(_elapsed / _duration);
            UpdateGeometry(frac);
            if (_elapsed >= _duration) Destroy(gameObject);
        }

        private void UpdateGeometry(float frac)
        {
            float easeOut = 1f - (1f - frac) * (1f - frac);
            float radius = Mathf.Lerp(0.38f, _isFinisher ? 1.72f : 1.26f, easeOut) * _scale;
            float lift = Mathf.Lerp(0.06f, _isFinisher ? 0.42f : 0.26f, easeOut) * _scale;
            float arcWidth = Mathf.Lerp(_isFinisher ? 0.25f : 0.20f, 0.05f, frac) * _scale;
            float alpha = 1f - frac * frac;
            Color colStart = new Color(0.76f, 0.96f, 1.0f, alpha * 0.96f);
            Color colEnd = new Color(1.0f, 1.0f, 1.0f, alpha);

            for (int i = 0; i < _arcSegments.Length; i++)
            {
                LineRenderer lr = _arcSegments[i];
                if (lr == null) continue;
                int pts = lr.positionCount;
                float a0 = _startAngles[i] - frac * 0.12f;
                float span = _arcSpans[i] * Mathf.Lerp(1.0f, 0.78f, frac);
                for (int p = 0; p < pts; p++)
                {
                    float u = p / (float)(pts - 1);
                    float ang = a0 + u * span;
                    float archBow = Mathf.Sin(u * Mathf.PI) * 0.12f * _scale;
                    Vector3 radial = _right * Mathf.Cos(ang) + _up * Mathf.Sin(ang);
                    lr.SetPosition(p, _center + radial * (radius + archBow) + _normal * (lift + archBow * 0.5f));
                }

                lr.widthMultiplier = arcWidth;
                lr.startColor = colStart;
                lr.endColor = colEnd;
            }

            if (_crestArcs != null)
            {
                float spread = Mathf.Lerp(0.35f, 1.85f, easeOut) * _scale;
                float crestH = Mathf.Lerp(0.28f, 1.45f, easeOut) * _scale;
                float crestW = Mathf.Lerp(0.24f, 0.04f, frac) * _scale;
                for (int c = 0; c < _crestArcs.Length; c++)
                {
                    LineRenderer lr = _crestArcs[c];
                    if (lr == null) continue;
                    float sideSign = c == 0 ? -1f : 1f;
                    Vector3 p0 = _center + _normal * (0.06f * _scale) + _right * (sideSign * 0.14f * _scale);
                    Vector3 p1 = _center + _right * (sideSign * spread * 0.65f) + _up * (crestH * 0.45f) + _normal * (0.28f * _scale);
                    Vector3 p2 = _center + _right * (sideSign * spread) + _up * crestH + _normal * (0.14f * _scale);
                    int pts = lr.positionCount;
                    for (int p = 0; p < pts; p++)
                    {
                        float t = p / (float)(pts - 1);
                        float omt = 1f - t;
                        lr.SetPosition(p, omt * omt * p0 + 2f * omt * t * p1 + t * t * p2);
                    }

                    lr.widthMultiplier = crestW;
                    lr.startColor = new Color(0.55f, 0.90f, 1.0f, alpha * 0.85f);
                    lr.endColor = new Color(1.0f, 1.0f, 1.0f, alpha);
                }
            }
        }

        private void OnDestroy()
        {
            if (_ringMat != null) Destroy(_ringMat);
            if (_crestMat != null) Destroy(_crestMat);
        }
    }

    public sealed class TransientRetractLine : MonoBehaviour
    {
        private LineRenderer _lr;
        private Material _ownedMat;
        private Vector3[] _fullPts;
        private float _baseWidth;
        private float _duration;
        private float _elapsed;
        private Color _headColor;
        private Color _tailColor;

        public void Init(LineRenderer lr, Material ownedMat, Vector3[] pts, float baseWidth, float duration, Color headColor, Color tailColor)
        {
            _lr = lr;
            _ownedMat = ownedMat;
            _fullPts = pts;
            _baseWidth = baseWidth;
            _duration = Mathf.Max(0.05f, duration);
            _headColor = headColor;
            _tailColor = tailColor;
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            float frac = Mathf.Clamp01(_elapsed / _duration);
            if (_lr != null && _fullPts != null && _fullPts.Length >= 2)
            {
                float tailT = frac * frac * 0.88f;
                int n = _fullPts.Length;
                for (int i = 0; i < n; i++)
                {
                    float u = Mathf.Lerp(tailT, 1f, i / (float)(n - 1));
                    float idx = u * (n - 1);
                    int i0 = Mathf.Clamp(Mathf.FloorToInt(idx), 0, n - 1);
                    int i1 = Mathf.Clamp(i0 + 1, 0, n - 1);
                    _lr.SetPosition(i, Vector3.Lerp(_fullPts[i0], _fullPts[i1], idx - i0));
                }

                float wScale = 1f - frac * 0.65f;
                _lr.startWidth = _baseWidth * 0.45f * wScale;
                _lr.endWidth = _baseWidth * 1.15f * wScale;
                float a = 1f - frac;
                _lr.startColor = new Color(_tailColor.r, _tailColor.g, _tailColor.b, _tailColor.a * a);
                _lr.endColor = new Color(_headColor.r, _headColor.g, _headColor.b, _headColor.a * a);
            }

            if (_elapsed >= _duration) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_ownedMat != null) Destroy(_ownedMat);
        }
    }

    public sealed class TransientBurstMotion : MonoBehaviour
    {
        private Material _ownedMat;
        private Vector3 _velocity;
        private float _gravity;
        private float _duration;
        private float _elapsed;
        private Vector3 _startScale;

        public void Init(Material ownedMat, Vector3 startPos, Vector3 initialVelocity, float duration, float gravity)
        {
            _ownedMat = ownedMat;
            transform.position = startPos;
            _velocity = initialVelocity;
            _duration = Mathf.Max(0.06f, duration);
            _gravity = gravity;
            _startScale = transform.localScale;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _elapsed += dt;
            _velocity.y += _gravity * dt;
            transform.position += _velocity * dt;
            if (_velocity.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(_velocity, Vector3.up);
            float t = Mathf.Clamp01(_elapsed / _duration);
            transform.localScale = Vector3.Lerp(_startScale, Vector3.zero, t);
            if (_elapsed >= _duration) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_ownedMat != null) Destroy(_ownedMat);
        }
    }
}
