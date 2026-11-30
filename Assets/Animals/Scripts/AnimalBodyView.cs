using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Boreal.Animals
{
    // Draws an animal's body parts on its capsule body, sized by the genome: legs, a neck with a head, horns,
    // eye stalks, armour plates and fins. The parts are simple shapes merged into one mesh per animal, built once
    // at birth, in a shade darker than the species colour. Parts have no colliders; only the body does.
    [DisallowMultipleComponent]
    public class AnimalBodyView : MonoBehaviour
    {
        const string PartsObjectName = "Body Parts";
        const string EyeshineObjectName = "Eyeshine";
        // The yellow-green of a deer's or cat's eyes in torchlight.
        static readonly Color EyeshineColor = new Color(0.75f, 0.95f, 0.45f);
        const string GlowObjectName = "Glow";
        // Bioluminescent blue-green, as most living light is (item 76).
        static readonly Color GlowColor = new Color(0.18f, 0.62f, 0.56f);
        // The glow shell is the body's own mesh, this much larger, so the light spills a little past the outline.
        const float GlowShellScale = 1.08f;
        // Normal offset (in Grubby's 1 m model space) that inflates a skinned glow shell by ~8% of body radius.
        const float SkinnedGlowExtrude = 0.022f;
        const float PartShade = 0.7f;
        const int FramesToCheckLift = 30;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
        static readonly int GlowExtrudeId = Shader.PropertyToID("_GlowExtrude");
        static readonly Dictionary<Color32, Material> materialsByColor = new Dictionary<Color32, Material>();
        static readonly Dictionary<PrimitiveType, Mesh> primitiveMeshes = new Dictionary<PrimitiveType, Mesh>();
        static Mesh eyeSphereMesh;
        static Material eyeshineMaterial;
        static Material glowMaterial;
        static Material skinnedGlowMaterial;

        readonly List<CombineInstance> pieces = new List<CombineInstance>();
        AnimalGenome genome;
        float fullLegReach;
        float? measuredGround;
        int liftCheckFrames;
        Mesh partsMesh;
        Mesh eyeshineMesh;
        MeshFilter partsFilter;
        MeshRenderer partsRenderer;

        // True once the legs have been fitted to the height the agent holds the body at. Until then nothing else
        // should move the body up or down (SeekFood waits before floating it in water).
        public bool HasMeasuredLift => !enabled || genome == null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCaches()
        {
            materialsByColor.Clear();
            primitiveMeshes.Clear();
            eyeSphereMesh = null;
            eyeshineMaterial = null;
            glowMaterial = null;
            skinnedGlowMaterial = null;
            fittedBodies.Clear();
        }

        // fullLegReach: how far below the body a full-size leg reaches, in world units.
        public void Build(AnimalGenome bodyGenome, float fullLegReach, Color speciesColor)
        {
            genome = bodyGenome;
            this.fullLegReach = Mathf.Max(0f, fullLegReach);
            measuredGround = null;
            liftCheckFrames = 0;
            enabled = true;
            this.speciesColor = speciesColor;
            grubby = GrubbyLook.Current;
            if (grubby != null) UseGrubbyBody();
            if (grubby != null) UseGrubbyRig();
            PreparePartsObject();
            Rebuild();
            SetColor(speciesColor);
        }

        // ---- Grubby (item 33): the modelled body and parts, when Resources holds GrubbyLook ----

        GrubbyLook grubby;
        Color speciesColor = Color.white;
        // How the model sits in the body's own mesh space: scaled to the length of the body it replaces, standing on
        // the same base.
        float grubbyScale = 1f;
        Vector3 grubbyOffset;
        readonly List<GrubbyLook.Palette> partPalettes = new List<GrubbyLook.Palette>();

        struct FittedBody
        {
            public Mesh mesh;
            public float scale;
            public Vector3 offset;
        }
        // One fitted copy of Grubby's body for each mesh it replaces, and the same lookup from the copy itself, since
        // the young are copies of their parents and already carry it.
        static readonly Dictionary<Mesh, FittedBody> fittedBodies = new Dictionary<Mesh, FittedBody>();

        static readonly Color EyeWhiteColor = new Color(0.95f, 0.95f, 0.95f);
        static readonly Color PupilColor = new Color(0.02f, 0.02f, 0.025f);
        static readonly Color PartMouthColor = new Color(199f / 255f, 0f, 1f / 255f);
        static readonly Color PartTeethColor = new Color(249f / 255f, 251f / 255f, 250f / 255f);
        // Horns, fins and plates take a dark shade of the species colour.
        const float HardShade = 0.4f;

        // Swaps the capsule's mesh for Grubby's body, as long as the body it replaces and standing on the same base, and
        // gives the renderer the mouth, teeth and tongue materials after the body's own.
        void UseGrubbyBody()
        {
            MeshFilter filter = GetComponent<MeshFilter>();
            MeshRenderer body = GetComponent<MeshRenderer>();
            if (filter == null || filter.sharedMesh == null || body == null)
            {
                grubby = null;
                return;
            }

            if (!fittedBodies.TryGetValue(filter.sharedMesh, out FittedBody fitted) || fitted.mesh == null)
            {
                Bounds replaced = filter.sharedMesh.bounds, model = grubby.body.bounds;
                float scale = replaced.size.z / Mathf.Max(0.0001f, model.size.z);
                Vector3 offset = new Vector3(replaced.center.x - scale * model.center.x,
                                             replaced.min.y - scale * model.min.y,
                                             replaced.center.z - scale * model.center.z);
                Vector3[] vertices = grubby.body.vertices;
                for (int i = 0; i < vertices.Length; i++) vertices[i] = vertices[i] * scale + offset;
                Mesh mesh = Instantiate(grubby.body);
                mesh.name = "Grubby Body (fitted)";
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                fitted = new FittedBody { mesh = mesh, scale = scale, offset = offset };
                fittedBodies[filter.sharedMesh] = fitted;
                fittedBodies[mesh] = fitted;
            }

            filter.sharedMesh = fitted.mesh;
            grubbyScale = fitted.scale;
            grubbyOffset = fitted.offset;

            Material skin = body.sharedMaterial;
            int count = Mathf.Max(1, fitted.mesh.subMeshCount);
            if (body.sharedMaterials.Length != count)
            {
                Material[] materials = new Material[count];
                for (int i = 0; i < count; i++)
                {
                    materials[i] = i == grubby.skinSubmesh || grubby.bodyMaterials == null ||
                                   i >= grubby.bodyMaterials.Length || grubby.bodyMaterials[i] == null
                        ? skin
                        : grubby.bodyMaterials[i];
                }
                body.sharedMaterials = materials;
            }
        }

        // A point of the model, in the unscaled metres the parts are laid out in.
        Vector3 GrubbyPoint(Vector3 model, Vector3 bodyScale) =>
            Vector3.Scale(model * grubbyScale + grubbyOffset, bodyScale);

        // ---- The rigged Grubby: the animated body, with each part on its socket bone ----

        const string RigObjectName = "Grubby Rig";
        const string RigPartObjectName = "Grubby Part";
        // Real seconds a dead animal's body stays to play its death clip.
        const float CorpseSeconds = 2.5f;
        static readonly int StateId = Animator.StringToHash("State");
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int HasLegsId = Animator.StringToHash("HasLegs");
        static readonly int InWaterId = Animator.StringToHash("InWater");
        static readonly int DieId = Animator.StringToHash("Die");

        Transform rig;
        Animator rigAnimator;
        SkinnedMeshRenderer rigSkin;
        readonly Dictionary<string, Transform> sockets = new Dictionary<string, Transform>();
        readonly Dictionary<MeshRenderer, GrubbyLook.Palette[]> rigPartPalettes = new Dictionary<MeshRenderer, GrubbyLook.Palette[]>();
        readonly List<Mesh> rigPartMeshes = new List<Mesh>();
        // How far the body is held above the ground on its legs, so a dead body can drop to the ground as it rolls over.
        float heldAboveGround;

        // Whether the animal is drawn by the animated rig.
        public bool IsAnimated => rig != null && rigAnimator != null;

        // The rig sits where the still body would, so the two match; the capsule's own renderer is hidden. The young
        // are copies of their parents and arrive with the parent's rig, which is reused.
        void UseGrubbyRig()
        {
            if (grubby.rig == null || grubby.socketNames == null) return;
            rig = transform.Find(RigObjectName);
            if (rig == null)
            {
                rig = Instantiate(grubby.rig, transform).transform;
                rig.name = RigObjectName;
                foreach (Transform child in rig.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = gameObject.layer;
            }

            rig.localPosition = grubbyOffset;
            rig.localRotation = grubby.turned ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            rig.localScale = Vector3.one * grubbyScale;
            rigAnimator = rig.GetComponentInChildren<Animator>();
            rigSkin = rig.GetComponentInChildren<SkinnedMeshRenderer>();
            if (rigAnimator != null)
            {
                // The clips play in real time, so they stay readable when the simulation runs fast.
                rigAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
                rigAnimator.cullingMode = AnimatorCullingMode.CullCompletely;
                rigAnimator.applyRootMotion = false;
            }

            sockets.Clear();
            foreach (Transform bone in rig.GetComponentsInChildren<Transform>(true))
                if (bone.name.StartsWith("socket_")) sockets[bone.name] = bone;
            if (TryGetComponent(out MeshRenderer body)) body.enabled = false;
        }

        // Each part as its own mesh on its socket bone, in the bone's rest space, so it moves with the head, spine or
        // tail as the clips play. The shapes are the same as the still body's: laid out in the parts' space, then
        // carried to the bone.
        void BuildRigParts(BodyFrame frame, Vector3 bodyScale)
        {
            foreach (Transform socket in sockets.Values)
            {
                Transform old = socket.Find(RigPartObjectName);
                if (old != null) old.gameObject.SetActive(false);
            }
            rigPartPalettes.Clear();

            Transform partsSpace = partsFilter != null ? partsFilter.transform : transform;
            float longestLegs = frame.LongestLegs(genome);
            foreach (GrubbyLook.Part part in grubby.parts)
            {
                float size = genome.GetPartSize(part.site);
                if (size <= 0f || genome.GetPartType(part.site) != part.type || part.knub == null || part.grown == null) continue;
                string socketName = GrubbyLook.SocketName(part.site, part.side);
                if (!sockets.TryGetValue(socketName, out Transform socket) ||
                    !grubby.TryGetSocketRest(socketName, out Matrix4x4 rest)) continue;

                List<Vector3> points = PartVertices(part, frame, bodyScale, size, longestLegs);
                List<GrubbyLook.Palette> palettes = new List<GrubbyLook.Palette>();
                Dictionary<GrubbyLook.Palette, List<int>> triangles = new Dictionary<GrubbyLook.Palette, List<int>>();
                for (int sub = 0; sub < part.knub.subMeshCount; sub++)
                {
                    GrubbyLook.Palette palette = part.palettes != null && sub < part.palettes.Length ? part.palettes[sub] : GrubbyLook.Palette.Body;
                    if (!triangles.TryGetValue(palette, out List<int> list))
                    {
                        triangles[palette] = list = new List<int>();
                        palettes.Add(palette);
                    }
                    list.AddRange(part.knub.GetTriangles(sub));
                }
                if (part.type == BodyPartType.Neck)
                {
                    AppendNeckEyes(size, bodyScale, points, triangles, palettes);
                }

                Matrix4x4 toBone = rest.inverse * rig.worldToLocalMatrix * partsSpace.localToWorldMatrix;
                for (int i = 0; i < points.Count; i++) points[i] = toBone.MultiplyPoint3x4(points[i]);

                Transform holder = socket.Find(RigPartObjectName);
                if (holder == null)
                {
                    holder = new GameObject(RigPartObjectName).transform;
                    holder.SetParent(socket, false);
                    holder.gameObject.layer = gameObject.layer;
                    holder.gameObject.AddComponent<MeshFilter>();
                    holder.gameObject.AddComponent<MeshRenderer>();
                }
                holder.localPosition = Vector3.zero;
                holder.localRotation = Quaternion.identity;
                holder.localScale = Vector3.one;
                holder.gameObject.SetActive(true);

                MeshFilter filter = holder.GetComponent<MeshFilter>();
                Mesh mesh = filter.sharedMesh;
                // A copied child still holds its parent's mesh: make one of its own.
                if (mesh == null || !rigPartMeshes.Contains(mesh))
                {
                    mesh = new Mesh { name = "Grubby Part " + socketName };
                    rigPartMeshes.Add(mesh);
                }
                else mesh.Clear();
                mesh.SetVertices(points);
                mesh.subMeshCount = palettes.Count;
                for (int sub = 0; sub < palettes.Count; sub++) mesh.SetTriangles(triangles[palettes[sub]], sub);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                filter.sharedMesh = mesh;
                rigPartPalettes[holder.GetComponent<MeshRenderer>()] = palettes.ToArray();
            }

            if (partsFilter != null) partsFilter.sharedMesh = null;
        }

        // Idle or crawl follows whether the animal is really moving, not what it is doing: an animal can stand still while
        // seeking food (drinking, resting, waiting for a path) and move while idling (slowing to a stop). It starts
        // crawling above 15% of its top speed and stops below 5%, and keeps either for at least half a real second, so
        // the many short stops and starts of a fast-running simulation don't restart the crawl over and over.
        const float StartMovingShare = 0.15f;
        const float StopMovingShare = 0.05f;
        const float MinimumGaitSeconds = 0.5f;
        // The clips run in real time; the crawl speeds up with the simulation up to three times, so feet don't slide
        // too far, and stays readable beyond that.
        const float MaximumCrawlSpeedUp = 3f;
        // SeekFood's State values that the controller tells apart: it crawls in any state but these two.
        const int IdlingState = 0;
        const int WanderingState = 1;
        const int ActionLayer = 1;

        bool moving;
        float gaitChangedAt = float.NegativeInfinity;

        // Called by SeekFood every frame: what the animal is doing, how fast it moves against its own top speed, and
        // whether it is in water.
        public void Animate(int state, float speedShare, bool inWater)
        {
            if (rigAnimator == null || !rigAnimator.isActiveAndEnabled) return;
            bool wantsToMove = speedShare > (moving ? StopMovingShare : StartMovingShare);
            if (wantsToMove != moving && Time.unscaledTime - gaitChangedAt >= MinimumGaitSeconds)
            {
                moving = wantsToMove;
                gaitChangedAt = Time.unscaledTime;
            }

            rigAnimator.SetInteger(StateId, moving ? (state == IdlingState ? WanderingState : state) : IdlingState);
            float pace = Mathf.Clamp(speedShare, 0.5f, 1.5f) * Mathf.Clamp(Time.timeScale, 1f, MaximumCrawlSpeedUp);
            rigAnimator.SetFloat(SpeedId, pace);
            rigAnimator.SetBool(InWaterId, inWater);
        }

        // A grown neck has its own mouth and does the eating, so Grubby's own mouth closes as the neck grows: shut from
        // a full-grown neck, half shut at half size. GrubbyMouth holds the jaw there after each frame's animation.
        void CloseMouthForNeck()
        {
            float closed = genome.GetPartType(BodySite.Head) == BodyPartType.Neck ? Mathf.Clamp01(genome.GetPartSize(BodySite.Head)) : 0f;
            GrubbyMouth mouth = rig.GetComponent<GrubbyMouth>();
            if (closed <= 0f)
            {
                if (mouth != null) mouth.closed = 0f;
                return;
            }
            if (mouth == null) mouth = rig.gameObject.AddComponent<GrubbyMouth>();
            if (!mouth.Prepare(rig, grubby.rig.transform)) return;
            mouth.closed = closed;
        }

        // A one-off clip over whatever is playing: "Bite", "Eat" or "Hurt".
        // It isn't started again while it is still playing (eating calls it with every bite), and not at all while the
        // animal is off screen, where the trigger would wait and play late.
        public void PlayAction(string trigger)
        {
            if (rigAnimator == null || !rigAnimator.isActiveAndEnabled) return;
            if (rigSkin != null && !rigSkin.isVisible) return;
            AnimatorStateInfo playing = rigAnimator.GetCurrentAnimatorStateInfo(ActionLayer);
            if (playing.IsName(trigger) && playing.normalizedTime < 0.9f) return;
            if (rigAnimator.IsInTransition(ActionLayer) && rigAnimator.GetNextAnimatorStateInfo(ActionLayer).IsName(trigger)) return;
            rigAnimator.SetTrigger(trigger);
        }

        // As the animal dies its body stays a moment where it fell, playing the death clip, then goes. The animal itself
        // is destroyed at once, as before.
        public void LeaveCorpse()
        {
            if (rig == null || rigAnimator == null) return;
            Transform glow = rig.Find(GlowObjectName);
            if (glow != null) glow.gameObject.SetActive(false);
            if (sockets.TryGetValue("socket_head", out Transform head))
            {
                Transform eyes = head.Find(EyeshineObjectName);
                if (eyes != null) eyes.gameObject.SetActive(false);
            }
            rig.SetParent(null, true);
            rig.name = "Grubby Corpse";
            rigAnimator.SetTrigger(DieId);
            GrubbyCorpse corpse = rig.gameObject.AddComponent<GrubbyCorpse>();
            corpse.until = Time.unscaledTime + CorpseSeconds;
            corpse.drop = heldAboveGround;
            rig = null;
            rigAnimator = null;
            rigSkin = null;
        }

        // Extra vertical shaft height (in Grubby's 1 m model space) so an adult full-grown neck reaches ~7 m off the
        // ground into tall spruce shoots (more than double the imported mesh's height above the back).
        const float NeckExtraModelHeight = 1.30f;
        static readonly Vector3 NeckEyeGazeLeft = new Vector3(-0.08f, 0.05f, 0.995f).normalized;
        static readonly Vector3 NeckEyeGazeRight = new Vector3(0.08f, 0.05f, 0.995f).normalized;

        // Grubby's imported neck only rises ~0.68 model units above the back with a narrow 0.18-unit tip. Above the
        // forehead collar (y <= 0.55), stretch the shaft smoothly along a gentle S-curve while forming and scaling a
        // properly proportioned head (with its mouth and teeth) at the top.
        static Vector3 ShapeNeckModelPoint(Vector3 knub, Vector3 grown, float size)
        {
            float shaftBlend = Mathf.Clamp01(size);
            float headMorph = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.38f, shaftBlend));
            float headMask = Mathf.SmoothStep(0.92f, 1.05f, grown.y);
            Vector3 point = Vector3.LerpUnclamped(knub, grown, Mathf.Lerp(shaftBlend, headMorph, headMask));

            float collarMask = Mathf.SmoothStep(0.55f, 0.66f, grown.y) * (1f - headMask);
            if (collarMask > 0f)
            {
                const float shaftCenterZ = 0.295f;
                float swell = 1f + 0.30f * shaftBlend * collarMask;
                point.x *= swell;
                point.z = shaftCenterZ + (point.z - shaftCenterZ) * swell;
            }

            // Pivot at the bottom of the feather zone (0.92) so Y stays strictly monotonic across the neck-to-chin join.
            float headGrow = headMorph * (0.55f + 0.45f * shaftBlend) * headMask;
            if (headGrow > 0f)
            {
                Vector3 headPivot = new Vector3(0f, 0.92f, 0.30f);
                Vector3 headScale = Vector3.Lerp(Vector3.one, new Vector3(1.82f, 1.48f, 1.44f), headGrow);
                point = headPivot + Vector3.Scale(point - headPivot, headScale);
            }

            // Stretch the shaft; every vertex of the head (grown.y >= 1.04) translates rigidly together at liftT = 1.
            float shaftT = Mathf.Clamp01((grown.y - 0.55f) / (1.04f - 0.55f));
            if (shaftT > 0f)
            {
                float liftT = Mathf.SmoothStep(0f, 1f, shaftT);
                point.y += NeckExtraModelHeight * shaftBlend * liftT;
                point.z += shaftBlend * (0.28f * liftT - 0.05f * Mathf.Sin(Mathf.PI * shaftT));
            }

            return point;
        }

        bool TryGetNeckEyes(float size, Vector3 bodyScale,
                            out Vector3 leftEye, out Vector3 rightEye,
                            out Vector3 leftPupil, out Vector3 rightPupil,
                            out float eyeRadius, out float pupilRadius)
        {
            leftEye = rightEye = leftPupil = rightPupil = default;
            eyeRadius = pupilRadius = 0f;
            float shaftBlend = Mathf.Clamp01(size);
            if (grubby == null || shaftBlend <= 0.16f) return false;

            float eyeGrow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.16f, 0.42f, shaftBlend)) * (0.74f + 0.26f * shaftBlend);
            if (eyeGrow <= 0.001f) return false;

            float metresPerModelUnit = grubbyScale * (Mathf.Abs(bodyScale.x) + Mathf.Abs(bodyScale.y) + Mathf.Abs(bodyScale.z)) / 3f;
            eyeRadius = 0.036f * eyeGrow * metresPerModelUnit;
            pupilRadius = 0.56f * eyeRadius;

            Vector3 leftModel = ShapeNeckModelPoint(new Vector3(-0.033f, 0.688f, 0.292f), new Vector3(-0.041f, 1.216f, 0.598f), shaftBlend);
            Vector3 rightModel = ShapeNeckModelPoint(new Vector3(0.033f, 0.688f, 0.292f), new Vector3(0.041f, 1.216f, 0.598f), shaftBlend);

            leftEye = GrubbyPoint(leftModel, bodyScale) + NeckEyeGazeLeft * (0.04f * eyeRadius);
            rightEye = GrubbyPoint(rightModel, bodyScale) + NeckEyeGazeRight * (0.04f * eyeRadius);
            leftPupil = leftEye + NeckEyeGazeLeft * (0.55f * eyeRadius);
            rightPupil = rightEye + NeckEyeGazeRight * (0.55f * eyeRadius);
            return true;
        }

        void AppendNeckEyes(float size, Vector3 bodyScale, List<Vector3> vertices,
                            Dictionary<GrubbyLook.Palette, List<int>> triangles,
                            List<GrubbyLook.Palette> orderedPalettes)
        {
            if (!TryGetNeckEyes(size, bodyScale, out Vector3 leftEye, out Vector3 rightEye,
                                out Vector3 leftPupil, out Vector3 rightPupil,
                                out float eyeRadius, out float pupilRadius))
            {
                return;
            }

            Mesh sphere = EyeSphereMesh();
            Vector3[] unitVertices = sphere.vertices;
            int[] unitTriangles = sphere.triangles;

            void AddSphere(Vector3 center, float radius, GrubbyLook.Palette palette)
            {
                if (!triangles.TryGetValue(palette, out List<int> list))
                {
                    triangles[palette] = list = new List<int>();
                    orderedPalettes?.Add(palette);
                }
                int first = vertices.Count;
                for (int i = 0; i < unitVertices.Length; i++) vertices.Add(center + unitVertices[i] * radius);
                for (int i = 0; i < unitTriangles.Length; i++) list.Add(first + unitTriangles[i]);
            }

            AddSphere(leftEye, eyeRadius, GrubbyLook.Palette.EyeWhite);
            AddSphere(rightEye, eyeRadius, GrubbyLook.Palette.EyeWhite);
            AddSphere(leftPupil, pupilRadius, GrubbyLook.Palette.Pupil);
            AddSphere(rightPupil, pupilRadius, GrubbyLook.Palette.Pupil);
        }

        // A part's points in the parts' space: its knub blended to its full-grown shape by size, and legs fitted to the
        // ground (they grow until the foot reaches it, and stretch if the body is held higher than a full leg reaches).
        List<Vector3> PartVertices(GrubbyLook.Part part, BodyFrame frame, Vector3 bodyScale, float size, float longestLegs)
        {
            float blend = size, stretch = 1f;
            float socketY = GrubbyPoint(part.socket, bodyScale).y;
            if (part.type == BodyPartType.Legs)
            {
                float footY = frame.Bottom - (frame.Bottom - frame.Ground) * size / Mathf.Max(0.0001f, longestLegs);
                float reach = socketY - footY;
                float knubReach = socketY - GrubbyPoint(new Vector3(0f, part.knubBottom, 0f), bodyScale).y;
                float grownReach = socketY - GrubbyPoint(new Vector3(0f, part.grownBottom, 0f), bodyScale).y;
                blend = Mathf.Clamp01((reach - knubReach) / Mathf.Max(0.0001f, grownReach - knubReach));
                if (blend >= 1f) stretch = reach / Mathf.Max(0.0001f, grownReach);
            }

            Vector3[] knub = part.knub.vertices, grown = part.grown.vertices;
            List<Vector3> points = new List<Vector3>(knub.Length);
            if (part.type == BodyPartType.Neck)
            {
                for (int i = 0; i < knub.Length; i++)
                {
                    points.Add(GrubbyPoint(ShapeNeckModelPoint(knub[i], grown[i], size), bodyScale));
                }
                return points;
            }

            for (int i = 0; i < knub.Length; i++)
            {
                Vector3 point = GrubbyPoint(Vector3.LerpUnclamped(knub[i], grown[i], blend), bodyScale);
                if (stretch != 1f && point.y < socketY) point.y = socketY - (socketY - point.y) * stretch;
                points.Add(point);
            }
            return points;
        }

        // Every part the genome has, blended between its knub and its full-grown shape by its size and merged into one
        // mesh with a submesh per colour. Legs are fitted to the ground instead: they grow until the foot reaches it,
        // and stretch for the rest if the body is held higher than a full-grown leg is long.
        void BuildGrubbyParts(BodyFrame frame, Vector3 bodyScale)
        {
            List<Vector3> vertices = new List<Vector3>();
            Dictionary<GrubbyLook.Palette, List<int>> triangles = new Dictionary<GrubbyLook.Palette, List<int>>();
            float longestLegs = frame.LongestLegs(genome);
            for (int index = 0; index < AnimalGenome.SiteCount; index++)
            {
                BodySite site = (BodySite)index;
                float size = genome.GetPartSize(site);
                BodyPartType type = genome.GetPartType(site);
                if (size <= 0f || type == BodyPartType.None) continue;

                foreach (GrubbyLook.Part part in grubby.parts)
                {
                    if (part.site != site || part.type != type || part.knub == null || part.grown == null) continue;

                    int first = vertices.Count;
                    vertices.AddRange(PartVertices(part, frame, bodyScale, size, longestLegs));

                    for (int sub = 0; sub < part.knub.subMeshCount; sub++)
                    {
                        GrubbyLook.Palette palette = part.palettes != null && sub < part.palettes.Length
                            ? part.palettes[sub]
                            : GrubbyLook.Palette.Body;
                        if (!triangles.TryGetValue(palette, out List<int> list)) triangles[palette] = list = new List<int>();
                        foreach (int vertex in part.knub.GetTriangles(sub)) list.Add(first + vertex);
                    }
                    if (part.type == BodyPartType.Neck)
                    {
                        AppendNeckEyes(size, bodyScale, vertices, triangles, null);
                    }
                }
            }

            partPalettes.Clear();
            if (partsFilter == null) return;
            if (vertices.Count == 0)
            {
                partsFilter.sharedMesh = null;
                return;
            }

            if (partsMesh == null) partsMesh = new Mesh { name = "Animal Body Parts" };
            else partsMesh.Clear();
            partsMesh.SetVertices(vertices);
            partsMesh.subMeshCount = triangles.Count;
            int submesh = 0;
            foreach (KeyValuePair<GrubbyLook.Palette, List<int>> entry in triangles)
            {
                partsMesh.SetTriangles(entry.Value, submesh++);
                partPalettes.Add(entry.Key);
            }
            partsMesh.RecalculateNormals();
            partsMesh.RecalculateBounds();
            partsFilter.sharedMesh = partsMesh;
        }

        Color PaletteColor(GrubbyLook.Palette palette, Color species)
        {
            switch (palette)
            {
                case GrubbyLook.Palette.Hard:
                    Color hard = species * HardShade;
                    hard.a = 1f;
                    return hard;
                case GrubbyLook.Palette.EyeWhite: return EyeWhiteColor;
                case GrubbyLook.Palette.Pupil: return PupilColor;
                case GrubbyLook.Palette.Mouth: return PartMouthColor;
                case GrubbyLook.Palette.Teeth: return PartTeethColor;
                default: return species;
            }
        }

        public void SetColor(Color speciesColor)
        {
            this.speciesColor = speciesColor;
            MeshRenderer body = GetComponent<MeshRenderer>();
            if (partsRenderer == null || body == null || body.sharedMaterial == null)
            {
                return;
            }

            if (grubby != null)
            {
                // The species colour goes on the skin only; the mouth, teeth and tongue keep their own.
                MaterialPropertyBlock block = new MaterialPropertyBlock();
                block.SetColor(BaseColorId, speciesColor);
                block.SetColor(ColorId, speciesColor);
                body.SetPropertyBlock(null);
                body.SetPropertyBlock(block, Mathf.Clamp(grubby.skinSubmesh, 0, body.sharedMaterials.Length - 1));

                Material[] materials = new Material[partPalettes.Count];
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = PartMaterial(body.sharedMaterial, PaletteColor(partPalettes[i], speciesColor));
                partsRenderer.sharedMaterials = materials;

                if (rigSkin != null)
                {
                    rigSkin.SetPropertyBlock(null);
                    rigSkin.SetPropertyBlock(block, Mathf.Clamp(grubby.skinSubmesh, 0, rigSkin.sharedMaterials.Length - 1));
                }
                foreach (KeyValuePair<MeshRenderer, GrubbyLook.Palette[]> entry in rigPartPalettes)
                {
                    if (entry.Key == null) continue;
                    Material[] partMaterials = new Material[entry.Value.Length];
                    for (int i = 0; i < partMaterials.Length; i++)
                        partMaterials[i] = PartMaterial(body.sharedMaterial, PaletteColor(entry.Value[i], speciesColor));
                    entry.Key.sharedMaterials = partMaterials;
                }
                return;
            }

            Color shade = speciesColor * PartShade;
            shade.a = 1f;
            partsRenderer.sharedMaterial = PartMaterial(body.sharedMaterial, shade);
        }

        // Legs are sized to reach the ground from the height the navigation actually holds the body at, which is
        // only known once the agent has placed it.
        void LateUpdate()
        {
            if (genome == null)
            {
                return;
            }

            if (++liftCheckFrames > FramesToCheckLift)
            {
                enabled = false;
                return;
            }

            if (!TryGetComponent(out NavMeshAgent agent) || !agent.enabled || !agent.isOnNavMesh)
            {
                return;
            }

            float ground = agent.nextPosition.y - transform.position.y;
            enabled = false;
            if (Mathf.Abs(ground - EstimatedGround()) > 0.05f)
            {
                measuredGround = ground;
                Rebuild();
            }
        }

        void OnDestroy()
        {
            static void ReleaseMesh(Mesh mesh)
            {
                if (mesh == null) return;
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }

            ReleaseMesh(partsMesh);
            ReleaseMesh(eyeshineMesh);
            foreach (Mesh mesh in rigPartMeshes) ReleaseMesh(mesh);
        }

        void PreparePartsObject()
        {
            Transform parts = transform.Find(PartsObjectName);
            if (parts == null)
            {
                parts = new GameObject(PartsObjectName).transform;
                parts.SetParent(transform, false);
                // Drawn with the body, so camera settings for the animal's layer apply to its parts too.
                parts.gameObject.layer = gameObject.layer;
            }

            // Undo the body's uneven scale, so parts are laid out in metres and never skew.
            Vector3 scale = transform.lossyScale;
            parts.localPosition = Vector3.zero;
            parts.localRotation = Quaternion.identity;
            parts.localScale = new Vector3(1f / Mathf.Max(0.0001f, scale.x),
                                           1f / Mathf.Max(0.0001f, scale.y),
                                           1f / Mathf.Max(0.0001f, scale.z));

            if (!parts.TryGetComponent(out partsFilter)) partsFilter = parts.gameObject.AddComponent<MeshFilter>();
            if (!parts.TryGetComponent(out partsRenderer)) partsRenderer = parts.gameObject.AddComponent<MeshRenderer>();
        }

        void Rebuild()
        {
            pieces.Clear();
            MeshFilter bodyFilter = GetComponent<MeshFilter>();
            if (bodyFilter != null && bodyFilter.sharedMesh != null && genome != null && genome.IsValid)
            {
                Vector3 scale = transform.lossyScale;
                Bounds bounds = bodyFilter.sharedMesh.bounds;
                BodyFrame frame = new BodyFrame(Vector3.Scale(bounds.min, scale), Vector3.Scale(bounds.max, scale),
                                                measuredGround ?? EstimatedGround(bounds.min.y * scale.y));
                if (grubby != null)
                {
                    heldAboveGround = Mathf.Max(0f, frame.Bottom - frame.Ground);
                    if (IsAnimated) BuildRigParts(frame, scale);
                    else BuildGrubbyParts(frame, scale);
                    if (rigAnimator != null)
                    {
                        bool hasLegs = false;
                        for (int s = 0; s < AnimalGenome.SiteCount; s++)
                            hasLegs |= genome.GetPartType((BodySite)s) == BodyPartType.Legs && genome.GetPartSize((BodySite)s) > 0f;
                        rigAnimator.SetBool(HasLegsId, hasLegs);
                        CloseMouthForNeck();
                    }
                    BuildEyeshine(frame);
                    BuildGlow();
                    SetColor(speciesColor);
                    return;
                }

                for (int index = 0; index < AnimalGenome.SiteCount; index++)
                {
                    BodySite site = (BodySite)index;
                    float size = genome.GetPartSize(site);
                    if (size > 0f)
                    {
                        AddPart(frame, site, genome.GetPartType(site), size);
                    }
                }

                BuildEyeshine(frame);
            }

            BuildGlow();

            if (partsFilter == null)
            {
                return;
            }

            // An offspring starts with its parent's part object; never reuse or destroy the parent's mesh.
            if (pieces.Count == 0)
            {
                partsFilter.sharedMesh = null;
                return;
            }

            if (partsMesh == null)
            {
                partsMesh = new Mesh { name = "Animal Body Parts" };
            }
            else
            {
                partsMesh.Clear();
            }

            partsMesh.CombineMeshes(pieces.ToArray(), true, true);
            partsFilter.sharedMesh = partsMesh;
        }

        // How strongly an animal's eyes shine in the dark (item 75): not at all with ordinary eyes, fully from night
        // vision 0.8.
        public static float EyeshineStrength(float nightVision) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.8f, nightVision));

        // Two small dots on the front of the head (or on the eye stalks' pupils) that glow in the dark for animals with
        // night eyes, so the trait shows at a glance. On an animated Grubby they sit on socket_head so they nod and turn
        // with the head. Their brightness is in the vertex colour; the dark is a shader global DayClock sets, so nothing
        // here runs per frame. An offspring starts with its parent's object and gets its own mesh.
        void BuildEyeshine(BodyFrame frame)
        {
            Transform parts = partsFilter != null ? partsFilter.transform : null;
            Transform staticEyes = parts != null ? parts.Find(EyeshineObjectName) : null;
            Transform headSocket = null;
            Matrix4x4 headRest = Matrix4x4.identity;
            bool onRig = IsAnimated && grubby != null &&
                         sockets.TryGetValue("socket_head", out headSocket) &&
                         grubby.TryGetSocketRest("socket_head", out headRest);
            Transform rigEyes = headSocket != null ? headSocket.Find(EyeshineObjectName) : null;

            float strength = EyeshineStrength(genome[AnimalGene.NightVision]);
            if (strength <= 0f || parts == null || EyeshineMaterial() == null)
            {
                if (staticEyes != null) staticEyes.gameObject.SetActive(false);
                if (rigEyes != null) rigEyes.gameObject.SetActive(false);
                return;
            }

            if (onRig && staticEyes != null) staticEyes.gameObject.SetActive(false);
            else if (!onRig && rigEyes != null) rigEyes.gameObject.SetActive(false);

            Transform parent = onRig ? headSocket : parts;
            Transform eyes = onRig ? rigEyes : staticEyes;
            if (eyes == null)
            {
                eyes = new GameObject(EyeshineObjectName).transform;
                eyes.SetParent(parent, false);
                eyes.gameObject.layer = gameObject.layer;
                eyes.gameObject.AddComponent<MeshFilter>();
                MeshRenderer renderer = eyes.gameObject.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }

            eyes.localPosition = Vector3.zero;
            eyes.localRotation = Quaternion.identity;
            eyes.localScale = Vector3.one;
            eyes.gameObject.layer = gameObject.layer;
            eyes.gameObject.SetActive(true);
            eyes.GetComponent<MeshRenderer>().sharedMaterial = EyeshineMaterial();

            Vector3 bodyScale = transform.lossyScale;
            float radius = 0.06f * frame.Unit;
            Vector3 leftPosition, rightPosition;
            if (grubby != null &&
                genome.GetPartType(BodySite.Head) == BodyPartType.EyeStalks &&
                genome.GetPartSize(BodySite.Head) > 0f &&
                TryGetEyeStalkPupils(genome.GetPartSize(BodySite.Head), bodyScale, out Vector3 leftPupil, out Vector3 rightPupil))
            {
                radius = 0.045f * frame.Unit;
                Vector3 nudge = Vector3.forward * (0.015f * frame.Unit);
                leftPosition = leftPupil + nudge;
                rightPosition = rightPupil + nudge;
            }
            else if (grubby != null &&
                     genome.GetPartType(BodySite.Head) == BodyPartType.Neck &&
                     TryGetNeckEyes(genome.GetPartSize(BodySite.Head), bodyScale,
                                    out _, out _, out Vector3 neckLeftPupil, out Vector3 neckRightPupil,
                                    out _, out float neckPupilRadius))
            {
                radius = neckPupilRadius * 0.92f;
                leftPosition = neckLeftPupil + NeckEyeGazeLeft * (neckPupilRadius * 0.18f);
                rightPosition = neckRightPupil + NeckEyeGazeRight * (neckPupilRadius * 0.18f);
            }
            else if (grubby != null)
            {
                // Above Grubby's upper lip on the rounded brow, instead of down inside the mouth.
                radius = 0.05f * frame.Unit;
                leftPosition = GrubbyPoint(new Vector3(-0.11f, 0.50f, 0.43f), bodyScale);
                rightPosition = GrubbyPoint(new Vector3(0.11f, 0.50f, 0.43f), bodyScale);
            }
            else
            {
                // Plain capsule: on the front of the body's straight part, a little apart and sunk into the surface.
                float apart = 0.22f;
                float forward = 0.5f * frame.Length * Mathf.Sqrt(1f - 4f * apart * apart) - 0.3f * radius;
                leftPosition = new Vector3(frame.CentreX - apart * frame.Width, frame.Bottom + 0.68f * frame.Height, frame.CentreZ + forward);
                rightPosition = new Vector3(frame.CentreX + apart * frame.Width, frame.Bottom + 0.68f * frame.Height, frame.CentreZ + forward);
            }

            CombineInstance[] dots =
            {
                new CombineInstance { mesh = PrimitiveMesh(PrimitiveType.Sphere), transform = Matrix4x4.TRS(leftPosition, Quaternion.identity, Vector3.one * 2f * radius) },
                new CombineInstance { mesh = PrimitiveMesh(PrimitiveType.Sphere), transform = Matrix4x4.TRS(rightPosition, Quaternion.identity, Vector3.one * 2f * radius) }
            };

            if (eyeshineMesh == null) eyeshineMesh = new Mesh { name = "Animal Eyeshine" };
            else eyeshineMesh.Clear();
            eyeshineMesh.CombineMeshes(dots, true, true);
            if (onRig)
            {
                Matrix4x4 toBone = headRest.inverse * rig.worldToLocalMatrix * parts.localToWorldMatrix;
                Vector3[] vertices = eyeshineMesh.vertices;
                for (int i = 0; i < vertices.Length; i++) vertices[i] = toBone.MultiplyPoint3x4(vertices[i]);
                eyeshineMesh.vertices = vertices;
                eyeshineMesh.RecalculateBounds();
            }
            Color32[] colours = new Color32[eyeshineMesh.vertexCount];
            Color32 colour = EyeshineColor * strength;
            for (int index = 0; index < colours.Length; index++) colours[index] = colour;
            eyeshineMesh.colors32 = colours;
            eyes.GetComponent<MeshFilter>().sharedMesh = eyeshineMesh;
        }

        bool TryGetEyeStalkPupils(float size, Vector3 bodyScale, out Vector3 left, out Vector3 right)
        {
            left = right = default;
            if (grubby == null || grubby.parts == null) return false;
            float blend = Mathf.Clamp01(size);
            foreach (GrubbyLook.Part part in grubby.parts)
            {
                if (part.site != BodySite.Head || part.type != BodyPartType.EyeStalks ||
                    part.knub == null || part.grown == null || part.palettes == null) continue;
                int sub = System.Array.IndexOf(part.palettes, GrubbyLook.Palette.Pupil);
                if (sub < 0 || sub >= part.knub.subMeshCount) continue;
                Vector3[] knub = part.knub.vertices, grown = part.grown.vertices;
                int[] indices = part.knub.GetTriangles(sub);
                Vector3 leftSum = Vector3.zero, rightSum = Vector3.zero;
                int leftCount = 0, rightCount = 0;
                foreach (int index in indices)
                {
                    Vector3 model = Vector3.LerpUnclamped(knub[index], grown[index], blend);
                    Vector3 point = GrubbyPoint(model, bodyScale);
                    if (model.x < 0f) { leftSum += point; leftCount++; }
                    else if (model.x > 0f) { rightSum += point; rightCount++; }
                }
                if (leftCount == 0 || rightCount == 0) return false;
                left = leftSum / leftCount;
                right = rightSum / rightCount;
                return true;
            }
            return false;
        }

        // An animal with the glow perk (item 76) gives off a soft blue-green light in the dark: a shell over its body,
        // drawn added on top and faded in by the dark (Hidden/Boreal/Glow), so nothing runs per frame. On an animated
        // Grubby the shell is skinned to the rig's bones and extruded along its normals so it moves with every clip; on
        // a static body it is a slightly scaled child mesh. Only the skin submesh glows, never internal mouth parts.
        void BuildGlow()
        {
            Transform staticShell = transform.Find(GlowObjectName);
            Transform rigShell = rig != null ? rig.Find(GlowObjectName) : null;
            bool glows = genome != null && genome.IsValid && genome.HasPerk(AnimalPerk.Glow);

            if (IsAnimated && rigSkin != null && rigSkin.sharedMesh != null)
            {
                if (staticShell != null) staticShell.gameObject.SetActive(false);
                if (!glows || SkinnedGlowMaterial() == null)
                {
                    if (rigShell != null) rigShell.gameObject.SetActive(false);
                    return;
                }

                if (rigShell == null)
                {
                    rigShell = new GameObject(GlowObjectName).transform;
                    rigShell.SetParent(rig, false);
                    rigShell.gameObject.layer = gameObject.layer;
                }
                rigShell.localPosition = Vector3.zero;
                rigShell.localRotation = Quaternion.identity;
                rigShell.localScale = Vector3.one;
                rigShell.gameObject.layer = gameObject.layer;
                if (!rigShell.TryGetComponent(out SkinnedMeshRenderer skinned))
                {
                    skinned = rigShell.gameObject.AddComponent<SkinnedMeshRenderer>();
                }
                skinned.sharedMesh = rigSkin.sharedMesh;
                skinned.rootBone = rigSkin.rootBone;
                skinned.bones = rigSkin.bones;
                skinned.localBounds = rigSkin.localBounds;
                skinned.updateWhenOffscreen = false;
                skinned.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                skinned.receiveShadows = false;
                skinned.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                skinned.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

                int count = Mathf.Max(1, rigSkin.sharedMesh.subMeshCount);
                int skin = grubby != null ? Mathf.Clamp(grubby.skinSubmesh, 0, count - 1) : 0;
                Material[] materials = new Material[count];
                materials[skin] = SkinnedGlowMaterial();
                skinned.sharedMaterials = materials;
                rigShell.gameObject.SetActive(true);
                return;
            }

            if (rigShell != null) rigShell.gameObject.SetActive(false);
            MeshFilter bodyFilter = GetComponent<MeshFilter>();
            if (!glows || bodyFilter == null || bodyFilter.sharedMesh == null || GlowMaterial() == null)
            {
                if (staticShell != null) staticShell.gameObject.SetActive(false);
                return;
            }

            if (staticShell == null)
            {
                staticShell = new GameObject(GlowObjectName).transform;
                staticShell.SetParent(transform, false);
                staticShell.localScale = Vector3.one * GlowShellScale;
                staticShell.gameObject.layer = gameObject.layer;
                staticShell.gameObject.AddComponent<MeshFilter>();
                MeshRenderer renderer = staticShell.gameObject.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }

            staticShell.gameObject.SetActive(true);
            staticShell.GetComponent<MeshFilter>().sharedMesh = bodyFilter.sharedMesh;
            int subMeshCount = Mathf.Max(1, bodyFilter.sharedMesh.subMeshCount);
            int skinSubmesh = grubby != null ? Mathf.Clamp(grubby.skinSubmesh, 0, subMeshCount - 1) : 0;
            Material[] staticMaterials = new Material[subMeshCount];
            staticMaterials[skinSubmesh] = GlowMaterial();
            staticShell.GetComponent<MeshRenderer>().sharedMaterials = staticMaterials;
        }

        static Material GlowMaterial()
        {
            if (glowMaterial == null)
            {
                Shader shader = Shader.Find("Hidden/Boreal/Glow");
                if (shader != null)
                {
                    glowMaterial = new Material(shader) { name = "Glow" };
                    glowMaterial.SetColor(GlowColorId, GlowColor);
                    glowMaterial.SetFloat(GlowExtrudeId, 0f);
                }
            }

            return glowMaterial;
        }

        static Material SkinnedGlowMaterial()
        {
            if (skinnedGlowMaterial == null)
            {
                Shader shader = Shader.Find("Hidden/Boreal/Glow");
                if (shader != null)
                {
                    skinnedGlowMaterial = new Material(shader) { name = "Glow (Skinned)" };
                    skinnedGlowMaterial.SetColor(GlowColorId, GlowColor);
                    skinnedGlowMaterial.SetFloat(GlowExtrudeId, SkinnedGlowExtrude);
                }
            }

            return skinnedGlowMaterial;
        }

        static Material EyeshineMaterial()
        {
            if (eyeshineMaterial == null)
            {
                Shader shader = Shader.Find("Hidden/Boreal/Eyeshine");
                if (shader != null) eyeshineMaterial = new Material(shader) { name = "Eyeshine" };
            }

            return eyeshineMaterial;
        }

        float EstimatedGround()
        {
            MeshFilter bodyFilter = GetComponent<MeshFilter>();
            float bottom = bodyFilter != null && bodyFilter.sharedMesh != null
                ? bodyFilter.sharedMesh.bounds.min.y * transform.lossyScale.y
                : 0f;
            return EstimatedGround(bottom);
        }

        // The ground sits below the body's underside by the lift of the longest legs.
        float EstimatedGround(float bodyBottom)
        {
            float longestLegs = 0f;
            for (int index = 0; index < AnimalGenome.SiteCount; index++)
            {
                BodySite site = (BodySite)index;
                if (genome != null && genome.IsValid && genome.GetPartType(site) == BodyPartType.Legs)
                {
                    longestLegs = Mathf.Max(longestLegs, genome.GetPartSize(site));
                }
            }

            return bodyBottom - fullLegReach * longestLegs;
        }

        void AddPart(BodyFrame frame, BodySite site, BodyPartType type, float size)
        {
            float unit = frame.Unit;
            if (AnimalGenome.IsPaired(site))
            {
                AddPairedPart(frame, site, type, size, -1f);
                AddPairedPart(frame, site, type, size, 1f);
                return;
            }

            Vector3 anchor = frame.Anchor(site, 0f);
            switch (type)
            {
                case BodyPartType.Neck:
                {
                    float length = unit * 0.2f + AnimalBodyPlan.NeckReach * 0.8f * size;
                    Vector3 top = anchor + new Vector3(0f, 0.87f, 0.5f) * length;
                    AddLimb(PrimitiveType.Capsule, anchor, top, unit * (0.12f + 0.05f * size));
                    AddPiece(PrimitiveType.Sphere, top, Quaternion.identity, Vector3.one * unit * 0.28f);
                    break;
                }
                case BodyPartType.Horn:
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 root = anchor + new Vector3(side * frame.Width * 0.22f, 0f, 0f);
                        float length = unit * (0.15f + 0.55f * size);
                        AddLimb(PrimitiveType.Capsule, root, root + new Vector3(side * 0.15f, 0.5f, 0.85f) * length,
                                unit * (0.05f + 0.05f * size));
                    }
                    break;
                case BodyPartType.EyeStalks:
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 root = anchor + new Vector3(side * frame.Width * 0.18f, 0f, 0f);
                        Vector3 tip = root + new Vector3(side * 0.25f, 1f, 0.2f).normalized * unit * (0.12f + 0.6f * size);
                        AddLimb(PrimitiveType.Cylinder, root, tip, unit * 0.035f);
                        AddPiece(PrimitiveType.Sphere, tip, Quaternion.identity, Vector3.one * unit * (0.1f + 0.06f * size));
                    }
                    break;
                case BodyPartType.Plates when site == BodySite.Back:
                    foreach (float offset in new[] { -0.25f, 0f, 0.25f })
                    {
                        float height = unit * (0.12f + 0.4f * size);
                        AddPiece(PrimitiveType.Cube, new Vector3(frame.CentreX, frame.Top + height * 0.4f, frame.CentreZ + offset * frame.Length),
                                 Quaternion.identity, new Vector3(unit * 0.05f, height, frame.Length * 0.18f));
                    }
                    break;
                case BodyPartType.Plates:
                {
                    float length = frame.Length * (0.1f + 0.2f * size);
                    AddPiece(PrimitiveType.Cube, anchor + new Vector3(0f, 0f, -length * 0.5f), Quaternion.identity,
                             new Vector3(unit * 0.05f, frame.Height * (0.3f + 0.4f * size), length));
                    break;
                }
                case BodyPartType.Fins when site == BodySite.Back:
                {
                    float height = unit * (0.1f + 0.45f * size);
                    AddPiece(PrimitiveType.Cube,
                             new Vector3(frame.CentreX, frame.Top + height * 0.4f, frame.CentreZ - 0.1f * frame.Length),
                             Quaternion.Euler(-20f, 0f, 0f),
                             new Vector3(unit * 0.04f, height, frame.Length * (0.15f + 0.15f * size)));
                    break;
                }
                case BodyPartType.Fins:
                {
                    float length = frame.Length * (0.1f + 0.3f * size);
                    AddPiece(PrimitiveType.Cube, anchor + new Vector3(0f, 0f, -length * 0.5f), Quaternion.identity,
                             new Vector3(unit * 0.04f, frame.Height * (0.4f + 0.5f * size), length));
                    break;
                }
            }
        }

        void AddPairedPart(BodyFrame frame, BodySite site, BodyPartType type, float size, float side)
        {
            float unit = frame.Unit;
            Vector3 anchor = frame.Anchor(site, side);
            switch (type)
            {
                case BodyPartType.Legs:
                {
                    // Reaches below the body by the leg's own length; the longest legs meet the ground.
                    float footY = frame.Bottom - (frame.Bottom - frame.Ground) * size / Mathf.Max(0.0001f, frame.LongestLegs(genome));
                    Vector3 foot = new Vector3(anchor.x + side * 0.15f * (anchor.y - footY), footY, anchor.z);
                    AddLimb(PrimitiveType.Cylinder, anchor, foot, unit * (0.06f + 0.08f * size));
                    break;
                }
                case BodyPartType.Plates:
                    AddPiece(PrimitiveType.Cube,
                             new Vector3(anchor.x + side * unit * 0.03f, frame.Bottom + frame.Height * 0.55f, anchor.z),
                             Quaternion.identity,
                             new Vector3(unit * 0.05f, frame.Height * (0.25f + 0.35f * size), frame.Length * (0.18f + 0.1f * size)));
                    break;
                case BodyPartType.Fins:
                {
                    float span = unit * (0.12f + 0.5f * size);
                    AddPiece(PrimitiveType.Cube, anchor + new Vector3(side * span * 0.5f, 0f, 0f),
                             Quaternion.Euler(0f, 0f, side * -15f),
                             new Vector3(span, unit * 0.04f, frame.Length * 0.14f));
                    break;
                }
            }
        }

        // A cylinder or capsule stretched between two points (both primitives are 2 units tall along Y).
        void AddLimb(PrimitiveType shape, Vector3 from, Vector3 to, float thickness)
        {
            Vector3 direction = to - from;
            float length = direction.magnitude;
            if (length < 0.001f)
            {
                return;
            }

            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, direction / length);
            AddPiece(shape, (from + to) * 0.5f, rotation, new Vector3(thickness, length * 0.5f, thickness));
        }

        void AddPiece(PrimitiveType shape, Vector3 position, Quaternion rotation, Vector3 size)
        {
            pieces.Add(new CombineInstance
            {
                mesh = PrimitiveMesh(shape),
                transform = Matrix4x4.TRS(position, rotation, size)
            });
        }

        static Mesh PrimitiveMesh(PrimitiveType shape)
        {
            if (primitiveMeshes.TryGetValue(shape, out Mesh mesh) && mesh != null)
            {
                return mesh;
            }

            GameObject temporary = GameObject.CreatePrimitive(shape);
            temporary.SetActive(false);
            mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(temporary);
            else DestroyImmediate(temporary);
            primitiveMeshes[shape] = mesh;
            return mesh;
        }

        // Welded low-poly unit sphere (radius 1) without UV-seam vertex splits, so RecalculateNormals keeps smooth
        // shading on eyeballs and pupils.
        static Mesh EyeSphereMesh()
        {
            if (eyeSphereMesh != null) return eyeSphereMesh;

            const int rings = 10;
            const int segments = 16;
            List<Vector3> verts = new List<Vector3>((rings - 1) * segments + 2) { Vector3.up };
            for (int r = 1; r < rings; r++)
            {
                float polar = Mathf.PI * r / rings;
                float sinP = Mathf.Sin(polar), cosP = Mathf.Cos(polar);
                for (int s = 0; s < segments; s++)
                {
                    float azimuth = 2f * Mathf.PI * s / segments;
                    verts.Add(new Vector3(sinP * Mathf.Sin(azimuth), cosP, sinP * Mathf.Cos(azimuth)));
                }
            }
            int southIndex = verts.Count;
            verts.Add(Vector3.down);

            List<int> tris = new List<int>(rings * segments * 6);
            void AddTri(int a, int b, int c)
            {
                Vector3 normal = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                if (Vector3.Dot(normal, verts[a] + verts[b] + verts[c]) < 0f) (b, c) = (c, b);
                tris.Add(a);
                tris.Add(b);
                tris.Add(c);
            }

            for (int s = 0; s < segments; s++)
            {
                int next = (s + 1) % segments;
                AddTri(0, 1 + s, 1 + next);
            }
            for (int r = 0; r < rings - 2; r++)
            {
                int row = 1 + r * segments;
                int nextRow = row + segments;
                for (int s = 0; s < segments; s++)
                {
                    int next = (s + 1) % segments;
                    AddTri(row + s, nextRow + s, nextRow + next);
                    AddTri(row + s, nextRow + next, row + next);
                }
            }
            int lastRow = 1 + (rings - 2) * segments;
            for (int s = 0; s < segments; s++)
            {
                int next = (s + 1) % segments;
                AddTri(lastRow + s, southIndex, lastRow + next);
            }

            eyeSphereMesh = new Mesh { name = "Grubby Eye Sphere" };
            eyeSphereMesh.SetVertices(verts);
            eyeSphereMesh.SetTriangles(tris, 0);
            eyeSphereMesh.RecalculateNormals();
            eyeSphereMesh.RecalculateBounds();
            return eyeSphereMesh;
        }

        // One material per colour keeps every animal of a species drawable in the same batch.
        static Material PartMaterial(Material template, Color color)
        {
            Color32 key = color;
            if (materialsByColor.TryGetValue(key, out Material material) && material != null)
            {
                return material;
            }

            material = new Material(template) { name = $"Body Parts {ColorUtility.ToHtmlStringRGB(color)}" };
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
            materialsByColor[key] = material;
            return material;
        }

        // The body's box in the animal's own unscaled space: +Z is forward, and the ground is below the body
        // by the leg lift.
        readonly struct BodyFrame
        {
            readonly Vector3 minimum;
            readonly Vector3 maximum;
            public readonly float Ground;

            public BodyFrame(Vector3 minimum, Vector3 maximum, float ground)
            {
                this.minimum = minimum;
                this.maximum = maximum;
                Ground = ground;
            }

            public float Width => maximum.x - minimum.x;
            public float Height => maximum.y - minimum.y;
            public float Length => maximum.z - minimum.z;
            public float CentreX => (minimum.x + maximum.x) * 0.5f;
            public float CentreZ => (minimum.z + maximum.z) * 0.5f;
            public float Bottom => minimum.y;
            public float Top => maximum.y;
            // A typical body dimension that part thickness and length scale with.
            public float Unit => (Width + Height + Length) / 3f;

            public Vector3 Anchor(BodySite site, float side) => site switch
            {
                BodySite.Head => new Vector3(CentreX, Bottom + 0.65f * Height, maximum.z - 0.08f * Length),
                BodySite.Back => new Vector3(CentreX, Top, CentreZ),
                BodySite.Tail => new Vector3(CentreX, Bottom + 0.5f * Height, minimum.z + 0.05f * Length),
                BodySite.FrontPair => new Vector3(CentreX + side * 0.45f * Width, Bottom + 0.35f * Height, CentreZ + 0.28f * Length),
                BodySite.MiddlePair => new Vector3(CentreX + side * 0.45f * Width, Bottom + 0.35f * Height, CentreZ),
                _ => new Vector3(CentreX + side * 0.45f * Width, Bottom + 0.35f * Height, CentreZ - 0.28f * Length)
            };

            public float LongestLegs(AnimalGenome genome)
            {
                float longest = 0f;
                for (int index = 0; index < AnimalGenome.SiteCount; index++)
                {
                    BodySite site = (BodySite)index;
                    if (genome.GetPartType(site) == BodyPartType.Legs)
                    {
                        longest = Mathf.Max(longest, genome.GetPartSize(site));
                    }
                }

                return longest;
            }
        }
    }

    // The body a dead animal leaves for a moment while its death clip plays (AnimalBodyView.LeaveCorpse).
    // Holds Grubby's jaw shut (by `closed`, 0 open to 1 shut) after the Animator has posed it, and tucks the tongue away,
    // for animals whose neck has its own mouth (AnimalBodyView.CloseMouthForNeck). Turning the jaw 45° up about its own
    // x axis closes the mouth with no gap, checked in Unity renders; further than that the chin creases.
    public sealed class GrubbyMouth : MonoBehaviour
    {
        const float ShutAngle = 45f;

        public float closed;
        Transform jaw, tongue;
        Quaternion jawRest;
        Vector3 tongueRest;

        // Finds the jaw and tongue, with their rest pose taken from the rig asset (a copied rig may be mid-clip).
        public bool Prepare(Transform rig, Transform restRig)
        {
            if (jaw != null) return true;
            jaw = Find(rig, "jaw");
            tongue = Find(rig, "tongue");
            Transform restJaw = Find(restRig, "jaw"), restTongue = Find(restRig, "tongue");
            if (jaw == null || restJaw == null) return false;
            jawRest = restJaw.localRotation;
            tongueRest = restTongue != null ? restTongue.localScale : Vector3.one;
            return true;
        }

        void LateUpdate()
        {
            if (jaw == null || closed <= 0f) return;
            Quaternion shut = jawRest * Quaternion.AngleAxis(ShutAngle, Vector3.right);
            jaw.localRotation = Quaternion.Slerp(jaw.localRotation, shut, closed);
            if (tongue != null) tongue.localScale = tongueRest * Mathf.Max(0.001f, 1f - closed);
        }

        static Transform Find(Transform root, string name)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }
    }

    public sealed class GrubbyCorpse : MonoBehaviour
    {
        // Real seconds the body takes to fall to the ground off its legs.
        const float FallSeconds = 0.5f;

        public float until;
        public float drop;
        float fallen;

        void Update()
        {
            if (Time.unscaledTime >= until)
            {
                Destroy(gameObject);
                return;
            }
            if (fallen >= drop) return;
            float step = Mathf.Min(drop - fallen, drop * Time.unscaledDeltaTime / FallSeconds);
            transform.position += Vector3.down * step;
            fallen += step;
        }
    }
}
