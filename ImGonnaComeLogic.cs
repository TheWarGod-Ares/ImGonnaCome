using System;
using System.Collections;
using System.IO;
using System.Reflection;
using BlackMagicAPI.Modules.Spells;
using BlackMagicAPI.Network;
using UnityEngine;
using UnityEngine.Networking;

namespace ImGonnaCome
{
    public class ImGonnaComeLogic : SpellLogic
    {
        private const int   SPELL_SIGNATURE = 0x4947433A;
        private const float EYE_HEIGHT      = 1.6f;
        private const int   MISSILE_COUNT   = 5;

        // Prefabs found via PageController (Kamehameha technique) + Resources fallback.
        private static GameObject _fireballGO;
        private static GameObject _missileGO;
        private static Material   _particleMat;

        // -----------------------------------------------------------------------
        public override bool CastSpell(
            PlayerMovement caster, PageController page,
            Vector3 spawnPos, Vector3 viewDir, int level) => true;

        public override void WriteData(
            DataWriter writer, PageController page,
            PlayerMovement caster, Vector3 spawnPos, Vector3 viewDir, int level)
        {
            writer.Write(SPELL_SIGNATURE);
            writer.Write(spawnPos.x); writer.Write(spawnPos.y); writer.Write(spawnPos.z);
            writer.Write(viewDir.x);  writer.Write(viewDir.y);  writer.Write(viewDir.z);
        }

        public override void SyncData(object[] values)
        {
            if (IsPrefab) return;
            try
            {
                if (values.Length < 7 || Convert.ToInt32(values[0]) != SPELL_SIGNATURE) return;
                var origin = new Vector3(Convert.ToSingle(values[1]), Convert.ToSingle(values[2]), Convert.ToSingle(values[3]));
                var dir    = new Vector3(Convert.ToSingle(values[4]), Convert.ToSingle(values[5]), Convert.ToSingle(values[6]));
                StartCoroutine(CastSequence(origin, dir));
            }
            catch (Exception e) { Debug.LogError("[ImGonnaCome] SyncData: " + e.Message); }
        }

        public override void OnPrefabCreatedAutomatically(GameObject prefab)
        {
            try
            {
                TryFindPrefabs();
                if (_particleMat == null)
                    foreach (var psr in FindObjectsOfType<ParticleSystemRenderer>())
                        if (psr.sharedMaterial != null) { _particleMat = psr.sharedMaterial; break; }
                Debug.Log("[ImGonnaCome] fireball=" + (_fireballGO != null ? _fireballGO.name : "null")
                        + " missile=" + (_missileGO != null ? _missileGO.name : "null"));
            }
            catch (Exception e) { Debug.LogWarning("[ImGonnaCome] OnPrefab: " + e.Message); }
        }

        // -----------------------------------------------------------------------
        // Find game prefabs: PageController first, then Resources by type name.
        // -----------------------------------------------------------------------
        private static void TryFindPrefabs()
        {
            foreach (var pc in Resources.FindObjectsOfTypeAll<PageController>())
            {
                var p = pc.spellprefab;
                if (p == null) continue;
                if (_fireballGO == null && p.GetComponent("FireballController") != null) _fireballGO = p;
                if (_missileGO  == null && p.GetComponent("MagicMissleController") != null) _missileGO = p;
                if (_fireballGO != null && _missileGO != null) return;
            }
            if (_fireballGO == null)
            {
                var ft = FindTypeByName("FireballController");
                if (ft != null)
                    foreach (var obj in Resources.FindObjectsOfTypeAll(ft))
                    { var c = obj as Component; if (c != null) { _fireballGO = c.gameObject; break; } }
            }
            if (_missileGO == null)
            {
                var mt = FindTypeByName("MagicMissleController");
                if (mt != null)
                    foreach (var obj in Resources.FindObjectsOfTypeAll(mt))
                    { var c = obj as Component; if (c != null) { _missileGO = c.gameObject; break; } }
            }
        }

        private static Type FindTypeByName(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                try { foreach (var t in asm.GetTypes()) if (t.Name == name) return t; } catch { }
            return null;
        }

        // -----------------------------------------------------------------------
        // Main cast sequence
        // -----------------------------------------------------------------------
        private IEnumerator CastSequence(Vector3 castOrigin, Vector3 castDir)
        {
            castDir = castDir.normalized;
            Transform casterTf = FindNearestPlayer(castOrigin);
            StartCoroutine(ShowAnnouncement(casterTf, castOrigin));

            // --- Audio ---
            string dllDir  = Path.GetDirectoryName(typeof(ImGonnaComeLogic).Assembly.Location);
            string wavPath = Path.Combine(dllDir, "Sounds", "ImGonnaCome.wav");
            string fileUrl = "file:///" + wavPath.Replace('\\', '/');
            var req = UnityWebRequestMultimedia.GetAudioClip(fileUrl, AudioType.WAV);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var aGo = new GameObject("IGCAudio");
                var src  = aGo.AddComponent<AudioSource>();
                src.spatialBlend = 0f; src.volume = 1f;
                src.clip = DownloadHandlerAudioClip.GetContent(req);
                src.Play();
                Destroy(aGo, src.clip.length + 1f);
            }
            else Debug.LogWarning("[ImGonnaCome] Audio: " + req.error + " | " + wavPath);
            req.Dispose();

            // Lazy prefab + material search
            if (_fireballGO == null || _missileGO == null) TryFindPrefabs();
            if (_particleMat == null)
                foreach (var psr in FindObjectsOfType<ParticleSystemRenderer>())
                    if (psr.sharedMaterial != null) { _particleMat = psr.sharedMaterial; break; }

            // --- FIREBALL ---
            Vector3 eye      = (casterTf != null ? casterTf.position : castOrigin) + Vector3.up * EYE_HEIGHT;
            Vector3 startPos = eye + castDir * 2.2f;
            Vector3 impactPos;

            if (_fireballGO != null)
            {
                // Use the game's real FireballController VISUALS (particles, lights), recolored white.
                // We destroy the FireballController script immediately so its own movement AI
                // cannot override our Rigidbody physics — that was what caused it to fly straight
                // to the look target instead of arcing under gravity.
                var fbGo = Instantiate(_fireballGO, startPos, Quaternion.LookRotation(castDir));
                RecolorToWhite(fbGo);

                // Kill the game's movement script — keep child particle/light children alive.
                foreach (var mb in fbGo.GetComponents<MonoBehaviour>())
                    if (mb.GetType().Name == "FireballController") { Destroy(mb); break; }

                // Drive movement ourselves with gravity.
                var fbRb = fbGo.GetComponent<Rigidbody>();
                if (fbRb == null) fbRb = fbGo.AddComponent<Rigidbody>();
                fbRb.isKinematic = false;
                fbRb.useGravity  = true;
                fbRb.velocity    = castDir * 22f;
                fbRb.drag        = 0.05f;

                float waited = 0f;
                Vector3 lastPos = startPos;
                while (fbGo != null && waited < 9f)
                {
                    lastPos = fbGo.transform.position;

                    // After 0.4 s (clears caster geometry) check for colliders.
                    if (waited > 0.4f)
                    {
                        bool fbHit = false;
                        foreach (var c in Physics.OverlapSphere(lastPos, 0.45f))
                        {
                            if (c.isTrigger) continue;
                            if (c.gameObject == fbGo) continue;
                            if (c.GetComponent("PlayerMovement") != null) continue;
                            fbHit = true; break;
                        }
                        if (fbHit) break;
                    }

                    waited += Time.deltaTime;
                    yield return null;
                }
                impactPos = lastPos;
                if (fbGo != null) Destroy(fbGo);
            }
            else
            {
                // Fallback: custom fireball with real gravity and fire trail.
                yield return StartCoroutine(FireCustomFireball(startPos, castDir));
                impactPos = _customFireballImpact;
            }

            // --- IMPACT ---
            StartCoroutine(SpawnWhiteExplosion(impactPos));
            StartCoroutine(SpawnGroundFlames(impactPos));
            yield return new WaitForSeconds(0.12f);

            // --- MISSILES: shoot upward from ground, then home ---
            Transform target = FindNearestPlayer(impactPos, casterTf?.gameObject);
            for (int i = 0; i < MISSILE_COUNT; i++)
            {
                Vector3 spawnOff = impactPos + new Vector3(
                    UnityEngine.Random.Range(-1.2f, 1.2f),
                    0.2f,
                    UnityEngine.Random.Range(-1.2f, 1.2f));

                if (_missileGO != null)
                    StartCoroutine(LaunchGameMissileUp(spawnOff, target));
                else
                    StartCoroutine(LaunchCustomMissileUp(spawnOff, target));

                yield return new WaitForSeconds(0.09f);
            }
        }

        // -----------------------------------------------------------------------
        // Custom fireball: Rigidbody physics (gravity) + particle fire trail.
        // Used when the game's FireballController prefab is not found.
        // -----------------------------------------------------------------------
        private Vector3 _customFireballImpact;

        private IEnumerator FireCustomFireball(Vector3 start, Vector3 dir)
        {
            _customFireballImpact = start + dir * 50f;

            var root = new GameObject("IGCFireball");
            root.transform.position = start;

            // Physics — gravity gives the arc
            var rb = root.AddComponent<Rigidbody>();
            rb.useGravity    = true;
            rb.isKinematic   = false;
            rb.drag          = 0.08f;
            rb.velocity      = dir * 22f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            // Core particle cluster (tight, bright)
            var coreGo   = new GameObject("Core");
            coreGo.transform.SetParent(root.transform, false);
            var corePs   = coreGo.AddComponent<ParticleSystem>();
            var coreMain = corePs.main;
            coreMain.loop            = true;
            coreMain.duration        = 999f;
            coreMain.startLifetime   = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
            coreMain.startSpeed      = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            coreMain.startSize       = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
            coreMain.startColor      = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.95f, 0.95f, 0.95f, 1f));
            coreMain.simulationSpace = ParticleSystemSimulationSpace.World;
            coreMain.maxParticles    = 300;
            var coreEm    = corePs.emission; coreEm.rateOverTime = 200f;
            var coreShape = corePs.shape;    coreShape.shapeType = ParticleSystemShapeType.Sphere; coreShape.radius = 0.05f;
            if (_particleMat != null) coreGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particleMat;

            // Trail: wispy, larger, lingers in the air behind the fireball
            var trailGo   = new GameObject("Trail");
            trailGo.transform.SetParent(root.transform, false);
            var trailPs   = trailGo.AddComponent<ParticleSystem>();
            var trailMain = trailPs.main;
            trailMain.loop            = true;
            trailMain.duration        = 999f;
            trailMain.startLifetime   = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
            trailMain.startSpeed      = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
            trailMain.startSize       = new ParticleSystem.MinMaxCurve(0.15f, 0.5f);
            trailMain.startColor      = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.9f), new Color(0.8f, 0.8f, 0.8f, 0.25f));
            trailMain.gravityModifier = new ParticleSystem.MinMaxCurve(0.15f);
            trailMain.simulationSpace = ParticleSystemSimulationSpace.World;
            trailMain.maxParticles    = 200;
            var trailEm    = trailPs.emission; trailEm.rateOverTime = 80f;
            var trailShape = trailPs.shape;    trailShape.shapeType = ParticleSystemShapeType.Sphere; trailShape.radius = 0.25f;
            if (_particleMat != null) trailGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particleMat;

            // Point light that flickers
            var lt = root.AddComponent<Light>();
            lt.type = LightType.Point; lt.color = Color.white; lt.intensity = 18f; lt.range = 18f;

            float elapsed = 0f;

            while (elapsed < 12f && root != null)
            {
                if (lt != null) lt.intensity = 18f + UnityEngine.Random.Range(-2f, 2f);

                // Skip collision for first 0.2 s to clear caster geometry
                if (elapsed > 0.2f)
                {
                    foreach (var c in Physics.OverlapSphere(root.transform.position, 0.4f))
                    {
                        if (c.isTrigger) continue;
                        if (c.gameObject == root) continue;
                        if (c.GetComponent("PlayerMovement") != null) continue;
                        _customFireballImpact = root.transform.position;
                        Destroy(root);
                        yield break;
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (root != null) { _customFireballImpact = root.transform.position; Destroy(root); }
        }

        // -----------------------------------------------------------------------
        // White ground flames: ring of fire particles that burn for 5 s then fade.
        // -----------------------------------------------------------------------
        private IEnumerator SpawnGroundFlames(Vector3 pos)
        {
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out hit, 10f)) pos = hit.point;

            var go = new GameObject("IGCFlames");
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps   = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration        = 7f;
            main.loop            = true;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(1.0f, 2.5f);
            main.startSpeed      = new ParticleSystem.MinMaxCurve(0.5f, 3f);
            main.startSize       = new ParticleSystem.MinMaxCurve(0.1f, 0.6f);
            main.startColor      = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.88f, 0.88f, 1f, 0.8f));
            main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.12f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles    = 300;
            var em    = ps.emission; em.rateOverTime = 55f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius    = 2.8f;
            if (_particleMat != null) go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particleMat;

            var lt = go.AddComponent<Light>();
            lt.type = LightType.Point; lt.color = Color.white; lt.intensity = 8f; lt.range = 10f;

            // Burn for 5 s
            float elapsed = 0f;
            while (elapsed < 5f && go != null) { elapsed += Time.deltaTime; yield return null; }

            // Fade out over 1.5 s
            elapsed = 0f;
            while (elapsed < 1.5f && go != null)
            {
                var emFade = ps.emission; emFade.rateOverTime = Mathf.Lerp(55f, 0f, elapsed / 1.5f);
                if (lt != null) lt.intensity = Mathf.Lerp(8f, 0f, elapsed / 1.5f);
                elapsed += Time.deltaTime;
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        // -----------------------------------------------------------------------
        // Game missile: upward launch -> 0.55 s -> hand off to game's homing AI.
        // -----------------------------------------------------------------------
        private IEnumerator LaunchGameMissileUp(Vector3 pos, Transform target)
        {
            var mg = Instantiate(_missileGO, pos, Quaternion.identity);
            RecolorToWhite(mg);

            var rb = mg.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.velocity = new Vector3(
                    UnityEngine.Random.Range(-2.5f, 2.5f),
                    UnityEngine.Random.Range(10f, 16f),
                    UnityEngine.Random.Range(-2.5f, 2.5f));
            }

            yield return new WaitForSeconds(0.55f);
            if (mg == null) yield break;

            RecolorToWhite(mg); // recolor again in case Awake reset colors

            MonoBehaviour mc = null;
            foreach (var mb in mg.GetComponents<MonoBehaviour>())
                if (mb.GetType().Name == "MagicMissleController") { mc = mb; break; }
            if (mc == null) yield break;

            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var tf = mc.GetType().GetField("MissleTarget", flags);
            if (tf != null && target != null) tf.SetValue(mc, target.gameObject);
            var vf = mc.GetType().GetField("desiredHomingMissleVelocity", flags);
            if (vf != null) vf.SetValue(mc, 18f);
            mc.StartCoroutine("SpawnMissles");
        }

        // -----------------------------------------------------------------------
        // Custom missile fallback: Rigidbody up then manual homing.
        // -----------------------------------------------------------------------
        private IEnumerator LaunchCustomMissileUp(Vector3 pos, Transform target)
        {
            var go = new GameObject("IGCMissile");
            go.transform.position = pos;

            var rb = go.AddComponent<Rigidbody>();
            rb.useGravity = true;
            rb.velocity   = new Vector3(
                UnityEngine.Random.Range(-2f, 2f),
                UnityEngine.Random.Range(10f, 16f),
                UnityEngine.Random.Range(-2f, 2f));

            var ps   = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop            = true;
            main.duration        = 999f;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(0.08f, 0.15f);
            main.startSpeed      = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize       = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
            main.startColor      = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.85f, 0.85f, 0.85f, 0.8f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles    = 80;
            var emMs    = ps.emission; emMs.rateOverTime = 90f;
            var shapeMs = ps.shape;    shapeMs.shapeType = ParticleSystemShapeType.Sphere; shapeMs.radius = 0.02f;
            if (_particleMat != null) go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particleMat;

            var lt = go.AddComponent<Light>();
            lt.type = LightType.Point; lt.color = Color.white; lt.intensity = 6f; lt.range = 5f;

            // Rise under gravity for 0.5 s
            yield return new WaitForSeconds(0.5f);
            if (go == null) yield break;

            Destroy(rb); // switch to manual homing
            float elapsed = 0f;
            while (elapsed < 8f && go != null)
            {
                if (target != null)
                {
                    var dest = target.position + Vector3.up * 0.8f;
                    go.transform.position = Vector3.MoveTowards(go.transform.position, dest, 16f * Time.deltaTime);
                    if (Vector3.Distance(go.transform.position, dest) < 0.4f) break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        // -----------------------------------------------------------------------
        // White explosion burst at impact point.
        // -----------------------------------------------------------------------
        private IEnumerator SpawnWhiteExplosion(Vector3 pos)
        {
            var go = new GameObject("IGCExplosion");
            go.transform.position = pos;

            var ps   = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration        = 0.15f;
            main.loop            = false;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSpeed      = new ParticleSystem.MinMaxCurve(6f, 18f);
            main.startSize       = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
            main.startColor      = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.88f, 0.88f, 0.88f, 0.9f));
            main.gravityModifier = new ParticleSystem.MinMaxCurve(0.25f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles    = 100;
            var em    = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)60, (short)90, 1, 0.01f) });
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.4f;
            if (_particleMat != null) go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particleMat;

            var ltGo = new GameObject("Flash");
            ltGo.transform.SetParent(go.transform, false);
            var lt = ltGo.AddComponent<Light>();
            lt.type = LightType.Point; lt.color = Color.white; lt.intensity = 70f; lt.range = 32f;

            float t = 0f;
            while (t < 0.5f) { if (lt) lt.intensity = Mathf.Lerp(70f, 0f, t / 0.5f); t += Time.deltaTime; yield return null; }
            Destroy(go);
        }

        // -----------------------------------------------------------------------
        // Recolor every visual component to white (Kamehameha technique).
        // -----------------------------------------------------------------------
        private static void RecolorToWhite(GameObject go)
        {
            if (go == null) return;
            foreach (var lt in go.GetComponentsInChildren<Light>(true))
                lt.color = Color.white;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = ps.main;
                m.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.85f, 0.85f, 0.85f, 0.8f));
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                try
                {
                    r.material.SetColor("_BaseColor",     Color.white);
                    r.material.SetColor("_Color",         Color.white);
                    r.material.SetColor("_EmissiveColor", Color.white * 2f);
                    r.material.SetColor("_EmissionColor", Color.white * 2f);
                    r.material.EnableKeyword("_EMISSION");
                }
                catch { }
            }
            foreach (var comp in go.GetComponentsInChildren<Component>(true))
            {
                if (comp == null || comp.GetType().Name != "LocalVolumetricFog") continue;
                try
                {
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    var pf = comp.GetType().GetField("parameters", flags);
                    if (pf != null)
                    {
                        var p = pf.GetValue(comp);
                        var af = p?.GetType().GetField("albedo", flags);
                        if (af != null) { af.SetValue(p, Color.white); pf.SetValue(comp, p); }
                    }
                }
                catch { }
            }
        }

        // -----------------------------------------------------------------------
        // "I'm Gonna Come!" floating text above caster's head.
        // -----------------------------------------------------------------------
        private IEnumerator ShowAnnouncement(Transform casterTf, Vector3 fallback)
        {
            var go = new GameObject("IGCText");
            var tm = go.AddComponent<TextMesh>();
            tm.text = "I'm Gonna Come!"; tm.fontSize = 200; tm.characterSize = 0.032f;
            tm.color = Color.white; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            var lt = go.AddComponent<Light>();
            lt.type = LightType.Point; lt.color = Color.white; lt.intensity = 60f; lt.range = 30f;
            float elapsed = 0f;
            while (elapsed < 3f)
            {
                go.transform.position = (casterTf != null ? casterTf.position : fallback) + Vector3.up * 3.2f;
                if (Camera.main != null) go.transform.rotation = Quaternion.LookRotation(Camera.main.transform.forward);
                elapsed += Time.deltaTime;
                yield return null;
            }
            Destroy(go);
        }

        // -----------------------------------------------------------------------
        private static Transform FindNearestPlayer(Vector3 pos, GameObject exclude = null)
        {
            Transform nearest = null; float bestDist = float.MaxValue;
            foreach (UnityEngine.Object obj in FindObjectsOfType(typeof(PlayerMovement)))
            {
                var pm = obj as PlayerMovement;
                if (pm == null || pm.gameObject == exclude) continue;
                float d = Vector3.Distance(pm.transform.position, pos);
                if (d < bestDist) { bestDist = d; nearest = pm.transform; }
            }
            return nearest;
        }
    }
}

