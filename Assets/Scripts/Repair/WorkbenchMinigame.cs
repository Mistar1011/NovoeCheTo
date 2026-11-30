using System;
using System.Collections;
using System.Collections.Generic;
using HangarGame.Core;
using HangarGame.Interaction;
using UnityEngine;

namespace HangarGame.Repair
{
    public class WorkbenchMinigame : MonoBehaviour
    {
        public GameManager game;
        [SerializeField] private GameObject platePrefab;

        private static readonly Color[] ChannelColors =
        {
            new Color(0.75f, 0.24f, 0.24f),
            new Color(0.20f, 0.56f, 0.72f),
            new Color(0.82f, 0.58f, 0.20f),
            new Color(0.24f, 0.62f, 0.38f)
        };

        private readonly List<GameObject> spawned = new List<GameObject>();
        private readonly List<Vector3> cachedLocalPoints = new List<Vector3>();
        private readonly List<Vector3> cachedHatchPoints = new List<Vector3>();
        private readonly Dictionary<int, Vector3> leftPins = new Dictionary<int, Vector3>();
        private readonly Dictionary<int, Vector3> rightPins = new Dictionary<int, Vector3>();

        private Transform pivotRef;
        private GameObject hatchRoot;
        private GameObject trayRoot;
        private GameObject coverPlate;
        private bool jaegerMode;
        private int boltsRemaining;
        private int stepsRemaining;

        private float panelW = 0.14f;
        private float panelH = 0.11f;
        private float boltScale = 0.020f;
        private float pinScale = 0.020f;
        private bool isThinProfile;

        private GameObject selectedObj;
        private int selectedId = -1;
        private int selectedSide = -1;
        private Color selectedOrigColor = Color.white;
        private Vector3 selectedBasePos;

        public bool IsComplete => boltsRemaining <= 0 && stepsRemaining <= 0;
        public string StatusText { get; private set; } = "";

        public event Action OnStepChanged;

        public void SetPlatePrefab(GameObject prefab) => platePrefab = prefab;

        public void Begin(Transform modelPivot, Bounds localBounds, Vector3 camLocalDir, bool isJaeger)
        {
            Clear();
            if (modelPivot == null) return;

            pivotRef = modelPivot;
            jaegerMode = isJaeger;

            Vector3 dir = camLocalDir.sqrMagnitude > 0.001f ? camLocalDir.normalized : Vector3.back;
            CollectPivotLocalPoints(modelPivot, cachedLocalPoints);
            Bounds meshBounds = ComputeBounds(cachedLocalPoints, localBounds);

            FindBestServiceBand(cachedLocalPoints, meshBounds, out float bandCenterX, out float bandY, out float bandW, out float bandH, out float bandFrontZ);

            float minExtent = Mathf.Min(meshBounds.size.x, meshBounds.size.y);
            float maxExtent = Mathf.Max(meshBounds.size.x, meshBounds.size.y);
            isThinProfile = minExtent < 0.14f || (maxExtent / Mathf.Max(0.01f, minExtent)) > 3.2f || bandW < 0.09f;

            if (isThinProfile)
            {
                panelW = Mathf.Clamp(bandW * 0.78f, 0.095f, 0.16f);
                panelH = Mathf.Clamp(bandH * 0.72f, 0.075f, 0.13f);
                float minDim = Mathf.Min(panelW, panelH);
                boltScale = Mathf.Clamp(minDim * 0.18f, 0.013f, 0.020f);
                pinScale = Mathf.Clamp(minDim * 0.21f, 0.015f, 0.022f);
            }
            else
            {
                float wMul = isJaeger ? 0.68f : 0.58f;
                float hMul = isJaeger ? 0.56f : 0.46f;
                panelW = Mathf.Clamp(bandW * wMul, isJaeger ? 0.12f : 0.082f, 0.32f);
                panelH = Mathf.Clamp(bandH * hMul, isJaeger ? 0.10f : 0.075f, 0.24f);
                float minDim = Mathf.Min(panelW, panelH);
                boltScale = Mathf.Clamp(minDim * 0.17f, 0.015f, 0.028f);
                pinScale = Mathf.Clamp(minDim * 0.19f, 0.016f, 0.028f);
            }

            hatchRoot = new GameObject("Service_Bay");
            hatchRoot.transform.SetParent(modelPivot, false);
            hatchRoot.transform.localPosition = new Vector3(bandCenterX, bandY, bandFrontZ) + dir * 0.006f;
            hatchRoot.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);
            spawned.Add(hatchRoot);

            BuildHatchSpacePoints();

            float coverFrontZ = FrontSurfaceZInRect(panelW * 0.46f, panelH * 0.46f, 0f);
            float coverZ = Mathf.Max(-0.001f, coverFrontZ + 0.002f);
            coverPlate = CreatePrimitive(PrimitiveType.Cube, "Service_Cover", hatchRoot.transform,
                new Vector3(0f, 0f, coverZ), new Vector3(panelW, panelH, 0.008f),
                new Color(0.15f, 0.18f, 0.22f), false);
            SpawnBolts(coverZ + 0.005f);
        }

        private GameObject CreatePrimitive(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Color color, bool keepCollider, bool emissive = false, float emMult = 0.4f)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().material = ModelUtils.CreateLitMaterial(color, emissive, emMult);
            if (!keepCollider) ModelUtils.DestroySafe(go.GetComponent<Collider>());
            spawned.Add(go);
            return go;
        }

        private void SetStatus(string text)
        {
            StatusText = text;
            OnStepChanged?.Invoke();
        }

        private void CollectPivotLocalPoints(Transform pivot, List<Vector3> outPts)
        {
            outPts.Clear();

            foreach (var mf in pivot.GetComponentsInChildren<MeshFilter>(false))
            {
                if (hatchRoot != null && mf.transform.IsChildOf(hatchRoot.transform)) continue;
                var r = mf.GetComponent<Renderer>();
                if (r == null || !r.enabled || mf.sharedMesh == null) continue;
                AppendMeshPoints(pivot, mf.transform, mf.sharedMesh, outPts, 450);
            }

            foreach (var smr in pivot.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (hatchRoot != null && smr.transform.IsChildOf(hatchRoot.transform)) continue;
                if (!smr.enabled || smr.sharedMesh == null) continue;

                Mesh m = smr.sharedMesh;
                if (m.isReadable)
                {
                    Mesh baked = new Mesh();
                    smr.BakeMesh(baked, true);
                    Vector3[] verts = baked.vertices;
                    int step = verts.Length > 900 ? verts.Length / 450 : 1;
                    for (int v = 0; v < verts.Length; v += step)
                        outPts.Add(pivot.InverseTransformPoint(smr.transform.TransformPoint(verts[v])));
                    ModelUtils.DestroySafe(baked);
                }
                else
                {
                    Bounds lb = smr.localBounds;
                    Vector3 c = lb.center, e = lb.extents;
                    for (int ix = -1; ix <= 1; ix += 2)
                        for (int iy = -1; iy <= 1; iy += 2)
                            for (int iz = -1; iz <= 1; iz += 2)
                                outPts.Add(pivot.InverseTransformPoint(smr.transform.TransformPoint(c + new Vector3(ix * e.x, iy * e.y, iz * e.z))));
                }
            }
        }

        private static void AppendMeshPoints(Transform pivot, Transform meshTr, Mesh m, List<Vector3> outPts, int maxSamples)
        {
            if (m.isReadable)
            {
                Vector3[] verts = m.vertices;
                int step = maxSamples > 0 && verts.Length > maxSamples * 2 ? verts.Length / maxSamples : 1;
                for (int v = 0; v < verts.Length; v += step)
                    outPts.Add(pivot.InverseTransformPoint(meshTr.TransformPoint(verts[v])));
                return;
            }

            Bounds mb = m.bounds;
            Vector3 c = mb.center, e = mb.extents;
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                        outPts.Add(pivot.InverseTransformPoint(meshTr.TransformPoint(c + new Vector3(ix * e.x, iy * e.y, iz * e.z))));
        }

        private static Bounds ComputeBounds(List<Vector3> pts, Bounds fallback)
        {
            if (pts.Count == 0) return fallback;
            Bounds b = new Bounds(pts[0], Vector3.zero);
            for (int i = 1; i < pts.Count; i++) b.Encapsulate(pts[i]);
            return b.size.sqrMagnitude > 0.0001f ? b : fallback;
        }

        private static void FindBestServiceBand(
            List<Vector3> pts, Bounds bounds,
            out float bestCenterX, out float bestY, out float bestW, out float bestH, out float bestFrontZ)
        {
            bestCenterX = bounds.center.x;
            bestY = bounds.center.y;
            bestW = bounds.size.x;
            bestH = bounds.size.y;
            bestFrontZ = bounds.min.z;

            if (pts.Count < 16) return;

            float bandHalfH = Mathf.Clamp(bounds.size.y * 0.11f, 0.025f, 0.08f);
            float frontCutoff = bounds.min.z + bounds.size.z * 0.70f;
            float bestScore = -1f;

            for (int step = 0; step < 9; step++)
            {
                float frac = Mathf.Lerp(0.32f, 0.78f, step / 8f);
                float candY = bounds.min.y + bounds.size.y * frac;

                float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                float minZ = float.PositiveInfinity;
                double sumX = 0;
                int count = 0;

                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 p = pts[i];
                    if (Mathf.Abs(p.y - candY) > bandHalfH || p.z > frontCutoff) continue;
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.z < minZ) minZ = p.z;
                    sumX += p.x;
                    count++;
                }

                if (count < 4) continue;
                float width = maxX - minX;
                float densityFactor = Mathf.Clamp01(count / 24f);
                float upperBias = 1f + frac * 0.25f;
                float score = width * densityFactor * upperBias;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestCenterX = Mathf.Lerp((minX + maxX) * 0.5f, (float)(sumX / count), 0.5f);
                    bestY = candY;
                    bestW = width;
                    bestH = bandHalfH * 2f;
                    bestFrontZ = minZ;
                }
            }
        }

        private void BuildHatchSpacePoints()
        {
            cachedHatchPoints.Clear();
            if (pivotRef == null || hatchRoot == null) return;

            for (int i = 0; i < cachedLocalPoints.Count; i++)
            {
                Vector3 wp = pivotRef.TransformPoint(cachedLocalPoints[i]);
                cachedHatchPoints.Add(hatchRoot.transform.InverseTransformPoint(wp));
            }
        }

        private float FrontSurfaceZAt(float x, float y, float radius, float fallbackZ = 0f)
        {
            if (cachedHatchPoints.Count == 0) return fallbackZ;

            float rSq = radius * radius;
            float maxZ = float.NegativeInfinity;
            bool hit = false;

            for (int i = 0; i < cachedHatchPoints.Count; i++)
            {
                Vector3 p = cachedHatchPoints[i];
                float dx = p.x - x;
                float dy = p.y - y;
                if (dx * dx + dy * dy <= rSq && p.z > maxZ)
                {
                    maxZ = p.z;
                    hit = true;
                }
            }

            if (hit) return Mathf.Clamp(maxZ, -0.025f, 0.095f);
            return fallbackZ;
        }

        private float FrontSurfaceZInRect(float halfW, float halfH, float fallbackZ = 0f)
        {
            if (cachedHatchPoints.Count == 0) return fallbackZ;
            float maxZ = float.NegativeInfinity;
            bool hit = false;

            for (int i = 0; i < cachedHatchPoints.Count; i++)
            {
                Vector3 p = cachedHatchPoints[i];
                if (Mathf.Abs(p.x) <= halfW && Mathf.Abs(p.y) <= halfH && p.z > maxZ)
                {
                    maxZ = p.z;
                    hit = true;
                }
            }

            return hit ? Mathf.Clamp(maxZ, -0.02f, 0.095f) : fallbackZ;
        }

        private Vector2 ClampToArmorAtY(float targetX, float targetY, float edgeMargin)
        {
            if (cachedHatchPoints.Count < 8) return new Vector2(targetX, targetY);

            float yTol = Mathf.Max(0.03f, panelH * 0.30f);
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            int count = 0;

            for (int i = 0; i < cachedHatchPoints.Count; i++)
            {
                Vector3 p = cachedHatchPoints[i];
                if (Mathf.Abs(p.y - targetY) > yTol || p.z < -0.045f) continue;
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                count++;
            }

            if (count < 2) return new Vector2(targetX, targetY);
            float span = maxX - minX;
            if (span <= edgeMargin * 2.2f)
                return new Vector2((minX + maxX) * 0.5f, targetY);

            float clampedX = Mathf.Clamp(targetX, minX + edgeMargin, maxX - edgeMargin);
            return new Vector2(clampedX, targetY);
        }

        private void SpawnBolts(float minBoltZ)
        {
            float bx = panelW * 0.36f, by = panelH * 0.34f;
            Vector2[] corners = { new Vector2(-bx, by), new Vector2(bx, by), new Vector2(-bx, -by), new Vector2(bx, -by) };

            boltsRemaining = corners.Length;
            stepsRemaining = jaegerMode ? 4 : 3;
            SetStatus($"Болты: {boltsRemaining}");

            for (int i = 0; i < corners.Length; i++)
            {
                float zFront = Mathf.Max(minBoltZ, FrontSurfaceZAt(corners[i].x, corners[i].y, 0.035f, 0.002f) + 0.006f);
                GameObject bolt = CreatePrimitive(PrimitiveType.Cylinder, $"Bolt_{i}", hatchRoot.transform,
                    new Vector3(corners[i].x, corners[i].y, zFront), new Vector3(boltScale, 0.011f, boltScale),
                    new Color(0.68f, 0.52f, 0.22f), false);
                bolt.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                bolt.AddComponent<SphereCollider>().radius = 0.9f;

                CreatePrimitive(PrimitiveType.Cylinder, "Washer", bolt.transform,
                    new Vector3(0f, -0.4f, 0f), new Vector3(1.4f, 0.35f, 1.4f),
                    new Color(0.22f, 0.25f, 0.30f), false);

                var clk = bolt.AddComponent<ClickableObject>();
                clk.promptText = "Болт — открутить";
                clk.onClick = () => UnscrewBolt(bolt, clk);
            }
        }

        private void UnscrewBolt(GameObject bolt, ClickableObject clk)
        {
            if (bolt == null) return;
            clk.isInteractable = false;
            boltsRemaining--;
            game?.PlaySfx(Sfx.Bolt);

            if (Application.isPlaying) StartCoroutine(AnimateBoltOut(bolt));
            else { spawned.Remove(bolt); ModelUtils.DestroySafe(bolt); }

            if (boltsRemaining <= 0)
            {
                game?.PlaySfx(Sfx.Success);
                if (Application.isPlaying) StartCoroutine(OpenCoverNextFrame());
                else BeginStep2();
            }
            else
            {
                SetStatus($"Болты: {boltsRemaining}");
            }
        }

        private IEnumerator AnimateBoltOut(GameObject bolt)
        {
            Vector3 startPos = bolt.transform.localPosition;
            Quaternion startRot = bolt.transform.localRotation;
            Vector3 endPos = startPos + new Vector3(0f, 0f, 0.06f);

            float t = 0f;
            while (t < 0.18f && bolt != null)
            {
                t += Time.deltaTime;
                float k = t / 0.18f;
                bolt.transform.localPosition = Vector3.Lerp(startPos, endPos, k);
                bolt.transform.localRotation = startRot * Quaternion.Euler(0f, k * 480f, 0f);
                yield return null;
            }

            spawned.Remove(bolt);
            ModelUtils.DestroySafe(bolt);
        }

        private IEnumerator OpenCoverNextFrame()
        {
            yield return new WaitForSeconds(0.12f);
            BeginStep2();
        }

        private void BeginStep2()
        {
            if (coverPlate != null)
            {
                spawned.Remove(coverPlate);
                ModelUtils.DestroySafe(coverPlate);
                coverPlate = null;
            }

            selectedObj = null;
            selectedId = -1;
            selectedSide = -1;

            if (jaegerMode) StartPlatesPhase();
            else StartWiresPhase();
        }

        private static int[] ShuffledIndices(int count)
        {
            int[] arr = new int[count];
            for (int i = 0; i < count; i++) arr[i] = i;
            for (int i = count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (arr[i], arr[j]) = (arr[j], arr[i]);
            }
            return arr;
        }

        private void StartWiresPhase()
        {
            leftPins.Clear();
            rightPins.Clear();
            stepsRemaining = 3;
            SetStatus("Провода: 3");

            int[] leftOrder = ShuffledIndices(3);
            int[] rightOrder = ShuffledIndices(3);
            // Guarantee at least one crossing so pairs are not all trivial straight lines
            if (leftOrder[0] == rightOrder[0] && leftOrder[1] == rightOrder[1] && leftOrder[2] == rightOrder[2])
            {
                int shift = UnityEngine.Random.Range(1, 3);
                rightOrder = new[] { leftOrder[shift % 3], leftOrder[(shift + 1) % 3], leftOrder[(shift + 2) % 3] };
            }

            float xSpan = panelW * 0.34f, yStep = panelH * 0.34f;
            float snapRad = Mathf.Max(0.03f, pinScale * 1.8f);
            float margin = pinScale * 0.75f;

            for (int row = 0; row < 3; row++)
            {
                float y = yStep - row * yStep;
                int leftId = leftOrder[row];
                int rightId = rightOrder[row];

                Vector2 lXY = ClampToArmorAtY(-xSpan, y, margin);
                Vector2 rXY = ClampToArmorAtY(xSpan, y, margin);
                if (rXY.x - lXY.x < pinScale * 2.4f)
                {
                    float mid = (lXY.x + rXY.x) * 0.5f;
                    float half = Mathf.Max(pinScale * 1.35f, xSpan * 0.6f);
                    lXY.x = mid - half;
                    rXY.x = mid + half;
                }

                float rectFront = FrontSurfaceZInRect(panelW * 0.48f, panelH * 0.48f, 0f);
                float zL = Mathf.Max(FrontSurfaceZAt(lXY.x, lXY.y, snapRad, 0.004f), rectFront * 0.85f) + pinScale * 0.95f;
                float zR = Mathf.Max(FrontSurfaceZAt(rXY.x, rXY.y, snapRad, 0.004f), rectFront * 0.85f) + pinScale * 0.95f;

                Vector3 lPos = new Vector3(lXY.x, lXY.y, zL);
                Vector3 rPos = new Vector3(rXY.x, rXY.y, zR);

                leftPins[leftId] = lPos;
                rightPins[rightId] = rPos;
                CreatePin(lPos, ChannelColors[leftId], leftId, 0);
                CreatePin(rPos, ChannelColors[rightId], rightId, 1);
            }
        }

        private void CreatePin(Vector3 localPos, Color c, int colorId, int side)
        {
            GameObject pin = CreatePrimitive(PrimitiveType.Sphere, $"Pin_{colorId}_{side}", hatchRoot.transform, localPos, Vector3.one * pinScale, c, false, true, 0.45f);
            pin.AddComponent<SphereCollider>().radius = 0.9f;
            var clk = pin.AddComponent<ClickableObject>();
            clk.promptText = $"Контакт #{colorId + 1}";
            clk.onClick = () => OnPinClicked(pin, colorId, side, c);
        }

        private void OnPinClicked(GameObject pin, int colorId, int side, Color origColor)
        {
            if (selectedObj == null)
            {
                SelectPin(pin, colorId, side, origColor);
                SetStatus($"Контакт #{colorId + 1} — выберите пару");
                return;
            }
            if (selectedObj == pin) return;

            if (selectedSide == side)
            {
                var prevClk = selectedObj.GetComponent<ClickableObject>();
                if (prevClk != null) prevClk.disableHover = false;
                selectedObj.GetComponent<Renderer>().material = ModelUtils.CreateLitMaterial(selectedOrigColor, true, 0.45f);
                selectedObj.transform.localScale = Vector3.one * pinScale;
                SelectPin(pin, colorId, side, origColor);
                return;
            }

            if (selectedId != colorId)
            {
                game?.PlaySfx(Sfx.Error);
                SetStatus("Неверный контакт");
                return;
            }

            Vector3 pL = leftPins[colorId], pR = rightPins[colorId];
            float pathFront = float.NegativeInfinity;
            for (int s = 0; s <= 4; s++)
            {
                float t = s / 4f;
                float fz = FrontSurfaceZAt(Mathf.Lerp(pL.x, pR.x, t), Mathf.Lerp(pL.y, pR.y, t), pinScale * 2.2f, 0f);
                if (fz > pathFront) pathFront = fz;
            }
            float wireZ = Mathf.Max(Mathf.Max(pL.z, pR.z), pathFront + pinScale * 0.70f) + 0.004f;
            Vector3 wL = new Vector3(pL.x, pL.y, wireZ);
            Vector3 wR = new Vector3(pR.x, pR.y, wireZ);

            GameObject wire = CreatePrimitive(PrimitiveType.Cylinder, $"Wire_{colorId}", hatchRoot.transform,
                (wL + wR) * 0.5f,
                new Vector3(pinScale * 0.42f, Vector3.Distance(wL, wR) * 0.5f, pinScale * 0.42f),
                origColor, false, true, 0.5f);
            wire.transform.localRotation = Quaternion.LookRotation(wR - wL) * Quaternion.Euler(90f, 0f, 0f);

            DisablePin(selectedObj, origColor);
            DisablePin(pin, origColor);

            selectedObj = null;
            selectedId = -1;
            selectedSide = -1;

            stepsRemaining--;
            game?.PlaySfx(Sfx.Wire);
            SetStatus(stepsRemaining <= 0 ? "Готово — жмите ГОТОВО или Пробел" : $"Провода: {stepsRemaining}");
            if (stepsRemaining <= 0) game?.PlaySfx(Sfx.Success);
        }

        private static void DisablePin(GameObject pin, Color color)
        {
            var clk = pin.GetComponent<ClickableObject>();
            if (clk != null) { clk.disableHover = true; clk.isInteractable = false; }
            pin.GetComponent<Renderer>().material = ModelUtils.CreateLitMaterial(color);
        }

        private void SelectPin(GameObject pin, int colorId, int side, Color origColor)
        {
            selectedObj = pin;
            selectedId = colorId;
            selectedSide = side;
            selectedOrigColor = origColor;

            var clk = pin.GetComponent<ClickableObject>();
            if (clk != null) clk.disableHover = true;
            pin.GetComponent<Renderer>().material = ModelUtils.CreateLitMaterial(Color.white, true, 0.7f);
            pin.transform.localScale = Vector3.one * (pinScale * 1.28f);
            game?.PlaySfx(Sfx.Click);
        }

        private void StartPlatesPhase()
        {
            stepsRemaining = 4;
            SetStatus("Платы: 4");

            float slotW = Mathf.Clamp(panelW * 0.36f, 0.036f, 0.088f);
            float slotH = Mathf.Clamp(panelH * 0.32f, 0.030f, 0.070f);
            float sx = Mathf.Max(panelW * 0.28f, slotW * 0.68f);
            float yTop = Mathf.Max(panelH * 0.24f, slotH * 0.68f);
            float yBot = -Mathf.Max(panelH * 0.18f, slotH * 0.68f);
            float snapRad = Mathf.Max(0.035f, slotW * 0.7f);

            Vector2[] rowPts =
            {
                new Vector2(-sx, yTop),
                new Vector2( sx, yTop),
                new Vector2(-sx, yBot),
                new Vector2( sx, yBot)
            };

            float minRowGapX = slotW * 1.24f;
            for (int r = 0; r < 2; r++)
            {
                int li = r * 2, ri = r * 2 + 1;
                Vector2 lXY = isThinProfile ? rowPts[li] : ClampToArmorAtY(rowPts[li].x, rowPts[li].y, slotW * 0.42f);
                Vector2 rXY = isThinProfile ? rowPts[ri] : ClampToArmorAtY(rowPts[ri].x, rowPts[ri].y, slotW * 0.42f);
                if (rXY.x - lXY.x < minRowGapX)
                {
                    float midX = (lXY.x + rXY.x) * 0.5f;
                    float halfGap = minRowGapX * 0.5f;
                    lXY.x = midX - halfGap;
                    rXY.x = midX + halfGap;
                }
                rowPts[li] = lXY;
                rowPts[ri] = rXY;
            }

            Vector3[] slotCoords = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float z = Mathf.Max(0.006f, FrontSurfaceZAt(rowPts[i].x, rowPts[i].y, snapRad, 0.002f) + 0.008f);
                slotCoords[i] = new Vector3(rowPts[i].x, rowPts[i].y, z);
            }

            int[] slotOrder = ShuffledIndices(4);
            int[] plateOrder = ShuffledIndices(4);
            if (plateOrder[0] == slotOrder[0] && plateOrder[1] == slotOrder[1] && plateOrder[2] == slotOrder[2] && plateOrder[3] == slotOrder[3])
                (plateOrder[0], plateOrder[1]) = (plateOrder[1], plateOrder[0]);

            for (int i = 0; i < 4; i++)
            {
                int slotId = slotOrder[i];
                Color slotCol = ChannelColors[slotId];
                GameObject slot = CreatePrimitive(PrimitiveType.Cube, $"Plate_Slot_{slotId}", hatchRoot.transform,
                    slotCoords[i], new Vector3(slotW, slotH, 0.011f), slotCol * 0.55f, true, true, 0.25f);
                var slotClk = slot.AddComponent<ClickableObject>();
                slotClk.promptText = $"Разъем #{slotId + 1}";
                Vector3 targetPos = slotCoords[i] + new Vector3(0f, 0f, 0.013f);
                slotClk.onClick = () => OnPlateSlotClicked(slot, slotClk, slotId, targetPos, slotCol);
            }

            // Place spare plates on a prominent front tray right behind the 3D rotation buttons
            Transform tableTop = transform.Find("Tabletop");
            Renderer topRend = tableTop != null ? tableTop.GetComponent<Renderer>() : null;
            float tableLocalY = topRend != null
                ? transform.InverseTransformPoint(new Vector3(transform.position.x, topRend.bounds.max.y, transform.position.z)).y + 0.022f
                : 0.832f;

            trayRoot = new GameObject("Plate_Tray");
            trayRoot.transform.SetParent(transform, false);
            trayRoot.transform.localPosition = new Vector3(0f, tableLocalY, -0.335f);
            trayRoot.transform.localRotation = Quaternion.Euler(28f, 0f, 0f);
            spawned.Add(trayRoot);

            const float traySpacing = 0.11f;
            CreatePrimitive(PrimitiveType.Cube, "Plate_Tray_Base", trayRoot.transform,
                new Vector3(0f, -0.015f, -0.004f), new Vector3(traySpacing * 4.2f, 0.011f, 0.078f),
                new Color(0.14f, 0.16f, 0.20f), false);

            float trayPlateScale = Mathf.Clamp(0.088f / Mathf.Clamp(slotW * 1.05f, 0.042f, 0.088f), 1.0f, 1.65f);
            for (int i = 0; i < 4; i++)
            {
                int plateId = plateOrder[i];
                Color pCol = ChannelColors[plateId];
                Vector3 trayPos = new Vector3((i - 1.5f) * traySpacing, 0.008f, 0f);

                GameObject plateObj = CreatePlateVisual(plateId, pCol, slotW);
                plateObj.transform.SetParent(trayRoot.transform, false);
                plateObj.transform.localPosition = trayPos;
                plateObj.transform.localScale = Vector3.one * trayPlateScale;
                spawned.Add(plateObj);

                var clk = plateObj.AddComponent<ClickableObject>();
                clk.promptText = $"Плата #{plateId + 1}";
                clk.onClick = () => OnPlateSelected(plateObj, plateId, pCol, trayPos);
            }
        }

        private GameObject CreatePlateVisual(int colorId, Color c, float slotWidth)
        {
            var holder = new GameObject($"Board_Plate_{colorId}");
            float targetMag = Mathf.Clamp(slotWidth * 1.05f, 0.042f, 0.088f);
            if (platePrefab != null)
            {
                var orient = new GameObject("Orient");
                orient.transform.SetParent(holder.transform, false);
                GameObject mesh = Instantiate(platePrefab, orient.transform, false);

                Renderer primary = PickPrimaryRenderer(mesh);
                if (primary != null)
                {
                    foreach (var r in mesh.GetComponentsInChildren<Renderer>(true))
                        if (r != primary && r.bounds.size.magnitude < primary.bounds.size.magnitude * 0.25f)
                            r.enabled = false;

                    Bounds b = primary.bounds;
                    if (b.size.sqrMagnitude > 0.0000001f)
                    {
                        mesh.transform.localScale *= targetMag / b.size.magnitude;
                        mesh.transform.position += orient.transform.position - primary.bounds.center;
                    }
                }
                orient.transform.localRotation = Quaternion.Euler(72f, 0f, 0f);
                foreach (var r in mesh.GetComponentsInChildren<Renderer>(true))
                    if (r.enabled) r.material = ModelUtils.CreateLitMaterial(c, true, 0.35f);
            }
            else
            {
                CreatePrimitive(PrimitiveType.Cube, "Box", holder.transform, Vector3.zero, new Vector3(targetMag * 0.85f, targetMag * 0.56f, 0.014f), c, false, true, 0.35f);
            }

            holder.AddComponent<BoxCollider>().size = new Vector3(Mathf.Max(0.065f, targetMag), Mathf.Max(0.048f, targetMag * 0.72f), 0.036f);
            return holder;
        }

        private void OnPlateSelected(GameObject plateObj, int colorId, Color c, Vector3 restPos)
        {
            if (selectedObj != null && selectedObj != plateObj)
            {
                var prev = selectedObj.GetComponent<ClickableObject>();
                if (prev != null) prev.disableHover = false;
                selectedObj.transform.localPosition = selectedBasePos;
            }

            selectedObj = plateObj;
            selectedId = colorId;
            selectedOrigColor = c;
            selectedBasePos = restPos;

            var clk = plateObj.GetComponent<ClickableObject>();
            if (clk != null) clk.disableHover = true;
            plateObj.transform.localPosition = restPos + new Vector3(0f, 0.024f, -0.018f);
            game?.PlaySfx(Sfx.Click);
            SetStatus($"Плата #{colorId + 1} — выберите разъем");
        }

        private void OnPlateSlotClicked(GameObject slotObj, ClickableObject slotClk, int slotId, Vector3 targetPos, Color slotColor)
        {
            if (selectedObj == null)
            {
                game?.PlaySfx(Sfx.Click);
                SetStatus("Сначала выберите плату");
                return;
            }
            if (selectedId != slotId)
            {
                game?.PlaySfx(Sfx.Error);
                SetStatus("Неверный разъем");
                return;
            }

            GameObject inserted = selectedObj;
            var pClk = inserted.GetComponent<ClickableObject>();
            if (pClk != null) { pClk.disableHover = true; pClk.isInteractable = false; }
            slotClk.disableHover = true;
            slotClk.isInteractable = false;

            selectedObj = null;
            selectedId = -1;
            slotObj.GetComponent<Renderer>().material = ModelUtils.CreateLitMaterial(slotColor, true, 0.6f);

            inserted.transform.SetParent(hatchRoot.transform, true);
            inserted.transform.localRotation = Quaternion.identity;
            if (Application.isPlaying) StartCoroutine(AnimatePlateInsert(inserted, targetPos, Vector3.one));
            else
            {
                inserted.transform.localPosition = targetPos;
                inserted.transform.localScale = Vector3.one;
            }

            stepsRemaining--;
            game?.PlaySfx(Sfx.Plate);
            SetStatus(stepsRemaining <= 0 ? "Готово — жмите ГОТОВО или Пробел" : $"Платы: {stepsRemaining}");
            if (stepsRemaining <= 0) game?.PlaySfx(Sfx.Success);
        }

        private static IEnumerator AnimatePlateInsert(GameObject plate, Vector3 endPos, Vector3 endScale)
        {
            Vector3 startPos = plate.transform.localPosition;
            Vector3 startScale = plate.transform.localScale;
            float t = 0f;
            while (t < 0.2f && plate != null)
            {
                t += Time.deltaTime;
                float k = t / 0.2f;
                plate.transform.localPosition = Vector3.Lerp(startPos, endPos, k);
                plate.transform.localScale = Vector3.Lerp(startScale, endScale, k);
                yield return null;
            }
            if (plate != null)
            {
                plate.transform.localPosition = endPos;
                plate.transform.localScale = endScale;
            }
        }

        public void Clear()
        {
            StopAllCoroutines();
            foreach (var go in spawned) ModelUtils.DestroySafe(go);
            spawned.Clear();
            cachedLocalPoints.Clear();
            cachedHatchPoints.Clear();
            leftPins.Clear();
            rightPins.Clear();
            pivotRef = null;
            hatchRoot = null;
            trayRoot = null;
            coverPlate = null;
            selectedObj = null;
            selectedId = -1;
            selectedSide = -1;
            boltsRemaining = 0;
            stepsRemaining = 0;
            SetStatus("");
        }

        private static Renderer PickPrimaryRenderer(GameObject root)
        {
            Renderer best = null;
            float bestMag = -1f;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                float mag = r.bounds.size.magnitude;
                if (mag > bestMag) { bestMag = mag; best = r; }
            }
            return best;
        }
    }
}
