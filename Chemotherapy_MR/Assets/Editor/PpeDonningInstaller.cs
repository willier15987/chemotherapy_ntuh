using System;
using System.Linq;
using Ace.Tutorial;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Phase2 PPE 穿戴改為實際拿取穿上：建立六件穿戴物與身體錨點，合併成一個依序穿戴步驟（WearSequenceHandler，影片保留示範）。
/// 髮帽、手套用 Models/Optimized 的模型；護目鏡、隔離衣、鞋套若有 Goggles／Gown／ShoeCovers.glb 就改用模型，
/// 否則用簡易替代外觀，之後放入模型重跑即可替換（換模型後會重新丟進器材箱，SupplyBoxLayout 會檢查都停在箱內）。脫除步驟不在此處理。
/// </summary>
public static class PpeDonningInstaller
{
    private const string Models = "Assets/Ace/Models/Optimized/";
    private const string Materials = "Assets/Ace/Mat/RuntimeModels/";
    // 擺位：2026-11-26 起桌子拿掉，六件都在地上的器材箱裡（2026-11-27 起由 SupplyBoxLayout 用物理自然堆放），不再有桌上標籤。
    // 隔離衣是依實物照片做的摺好模型（實物 31×25 cm）縮成 2/3、鞋套縮成 17 cm：原本桌上放不下（2026-11-12／17），沿用
    // 舊版單一手套物件，重跑時刪除
    private static readonly string[] LegacyItems = { "PPE_Gloves" };

    private enum Anchor { HeadTop, Eyes, Chest, Feet, Hands }

    // 2026-11-10 使用者要求：示範影片改為從頭到尾一支，五項合併成一個步驟，依序穿戴才前進；
    // 順序錯誤時戴不上，並跳出提示與提示音（WearSequenceHandler）。舊的五個步驟物件由此刪除。
    private const string WearStep = "Step1_DonPPE";
    private const string CompleteStep = "Step2_Complete";
    private static readonly string[] OldItemSteps = { "Step1_HairCap", "Step2_Goggles", "Step3_Gown", "Step4_ShoeCovers", "Step5_Gloves" };

    private class Spec
    {
        public string Name, Model;
        public Anchor Anchor;
        public float Distance;
        // 模型等比例縮到水平最長邊（公尺）；方塊替代外觀不受影響
        public float Size = 0.14f;
        public Func<Transform, GameObject> Placeholder;
        public Vector3 ModelRotation;
        // 模型改成單一顏色（內外層手套用顏色區分）；null = 保留模型原材質
        public Color? Tint;
        // > 0：模型原材質改成同色半透明（不透明度），護目鏡用
        public float ClearAlpha;
    }

    // 內外層手套顏色（2026-11-11 使用者要求用顏色區分，桌上標籤也要標示）
    private static readonly Color InnerGloveColor = new(0.18f, 0.45f, 0.92f);
    private static readonly Color OuterGloveColor = new(0.55f, 0.27f, 0.80f);

    private static Spec[] Specs => new[]
    {
        // 2026-11-06 使用者反映髮帽、手套比實物小：髮帽改 22 cm（戴上時的蓬鬆帽寬），手套一雙並排 28 cm（單隻約 25 cm 長）。
        // 物品變大後判定點（物品底部中心）離手／頭頂較遠，判定距離略放寬。
        new Spec { Name = "PPE_HairCap", Model = "HairCap", Anchor = Anchor.HeadTop, Distance = 0.2f, Size = 0.22f },
        // Goggles.glb／ShoeCovers.glb：Models/prepare_ppe_models.py 由使用者提供的模型減面產生（2026-11-17）。
        // 護目鏡實物大小（鏡腳摺起後寬 14.3 cm）；原檔鏡片朝北（Unity +Z），轉 180° 朝向桌子南側的學員。
        // 2026-11-18 使用者要求透明一點：改成半透明（之前避免放在半透明器材箱前，現在移到箱子南側的穿戴區）
        new Spec { Name = "PPE_Goggles", Model = "Goggles", Anchor = Anchor.Eyes, Distance = 0.15f, Placeholder = Goggles,
            Size = 0.143f, ModelRotation = new Vector3(0f, 180f, 0f), ClearAlpha = 0.4f },
        // Gown.glb：Models/prepare_folded_gown.py 依使用者實物照片（Models/FoldedGownPhotos）做的摺好隔離衣（2026-11-12）
        new Spec { Name = "PPE_Gown", Model = "Gown", Anchor = Anchor.Chest, Distance = 0.28f, Placeholder = Gown,
            Size = 0.20f },
        // 鞋套一雙實物 32×24 cm，格位放不下；使用者同意比照隔離衣縮小，2/3（21 cm）放不下，縮成 17 cm（約 53%）
        new Spec { Name = "PPE_ShoeCovers", Model = "ShoeCovers", Anchor = Anchor.Feet, Distance = 0.35f, Placeholder = ShoeCovers,
            Size = 0.17f },
        // SOP：內層手套戴在隔離衣袖口下，外層手套把袖口包住
        new Spec { Name = "PPE_InnerGloves", Model = "Gloves", Anchor = Anchor.Hands, Distance = 0.22f,
            Size = 0.28f, ModelRotation = new Vector3(-90f, 0f, 0f), Tint = InnerGloveColor },
        new Spec { Name = "PPE_OuterGloves", Model = "Gloves", Anchor = Anchor.Hands, Distance = 0.22f,
            Size = 0.28f, ModelRotation = new Vector3(-90f, 0f, 0f), Tint = OuterGloveColor },
    };

    // 面板文字以使用者定稿的語音稿（專案根目錄最新的 VoiceScript_*.csv 的 P2_0、P2_1）為準，這裡保持一致，
    // 重跑本工具才不會蓋回舊文字；改稿後執行 Tools/Ace/Apply Voice Script Texts 同步。
    // 2026-11-20 新版稿：開場只說按下一步開始，順序改列在穿戴步驟內文（使用者定稿；件數仍由 WearSequenceHandler 寫入進度列）
    private const string IntroBody =
        "請在線外依序完成 PPE 穿戴流程。\n按「下一步」開始穿戴。";
    private const string WearBody =
        "請依影片順序，逐件拿起裝備穿戴到身上。\n髮帽→護目鏡→防水隔離衣→鞋套→內層手套（藍）→外層手套（紫）。";

    private static GameObject Find(string name) => Resources.FindObjectsOfTypeAll<GameObject>()
        .First(g => g.scene.IsValid() && g.name == name);

    private static Transform Child(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (t == null)
        {
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
        }
        return t;
    }

    private static Bounds BoundsOf(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
        var b = renderers[0].bounds;
        foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    private static void Set(Object target, string field, Action<SerializedProperty> apply)
    {
        var so = new SerializedObject(target);
        apply(so.FindProperty(field));
        so.ApplyModifiedProperties();
    }

    /// <summary>
    /// 手套模型手指翹起，外觀高 12 cm，實物卻是扁的：碰撞體只取底部 GloveColliderHeight（2026-11-27 器材箱改成物理堆放，
    /// 整個外框當碰撞體會把整堆墊高、還會被擠得立起來）。外觀不變；底面與水平範圍不變。可重複套用。
    /// </summary>
    internal const float GloveColliderHeight = 0.05f;

    internal static void FlattenGloveCollider(BoxCollider box)
    {
        var size = box.size;
        if (size.y <= GloveColliderHeight) return;
        float bottom = box.center.y - size.y * 0.5f;
        box.size = new Vector3(size.x, GloveColliderHeight, size.z);
        box.center = new Vector3(box.center.x, bottom + GloveColliderHeight * 0.5f, box.center.z);
        EditorUtility.SetDirty(box);
    }

    internal static Material Mat(string name, Color color, float smoothness)
    {
        var path = Materials + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>
    /// 模型原材質（UnityGLTF）改成 URP Lit 半透明：沿用顏色、光滑度與烘焙法線貼圖。
    /// 只畫正面、不寫深度：整件同一顏色，前後兩層疊色與繪製順序無關，不會出現排序錯亂；透明物件的實心影子也關掉。
    /// </summary>
    private static void ApplyClear(GameObject model, string name, float alpha)
    {
        var path = Materials + name + "_Clear.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var source = r.sharedMaterial;
            if (source != null && source != mat && source.HasProperty("baseColorFactor"))
            {
                var color = source.GetColor("baseColorFactor");
                color.a = alpha;
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", 1f - source.GetFloat("roughnessFactor"));
                mat.SetTexture("_BumpMap", source.GetTexture("normalTexture"));
            }
            r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_ZWriteControl", 0f);
        BaseShaderGUI.SetMaterialKeywords(mat);
        mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
    }

    private static void Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    // ── 替代外觀（平放在桌上，單位公尺）─────────────────────

    private static GameObject Goggles(Transform parent)
    {
        var root = new GameObject("Placeholder").transform;
        root.SetParent(parent, false);
        var frame = Mat("PpeGoggleFrame", new Color(0.18f, 0.2f, 0.22f), 0.4f);
        var lens = Mat("PpeGoggleLens", new Color(0.62f, 0.82f, 0.9f), 0.85f);
        Box(root, "Frame", new Vector3(0f, 0.012f, 0f), new Vector3(0.14f, 0.024f, 0.055f), frame);
        Box(root, "Lens", new Vector3(0f, 0.025f, 0f), new Vector3(0.125f, 0.004f, 0.042f), lens);
        Box(root, "Strap", new Vector3(0f, 0.003f, -0.045f), new Vector3(0.12f, 0.006f, 0.035f), frame);
        return root.gameObject;
    }

    private static GameObject Gown(Transform parent)
    {
        var root = new GameObject("Placeholder").transform;
        root.SetParent(parent, false);
        var gown = Mat("PpeGown", new Color(0.95f, 0.84f, 0.36f), 0.2f);
        Box(root, "Folded", new Vector3(0f, 0.018f, 0f), new Vector3(0.14f, 0.036f, 0.13f), gown);
        Box(root, "TopFold", new Vector3(0f, 0.039f, -0.01f), new Vector3(0.13f, 0.006f, 0.1f), gown);
        return root.gameObject;
    }

    private static GameObject ShoeCovers(Transform parent)
    {
        var root = new GameObject("Placeholder").transform;
        root.SetParent(parent, false);
        var cover = Mat("PpeShoeCover", new Color(0.45f, 0.66f, 0.9f), 0.25f);
        Box(root, "Left", new Vector3(-0.035f, 0.015f, 0f), new Vector3(0.06f, 0.03f, 0.13f), cover);
        Box(root, "Right", new Vector3(0.035f, 0.015f, 0f), new Vector3(0.06f, 0.03f, 0.13f), cover);
        return root.gameObject;
    }

    /// <summary>
    /// 新加入的 PPE 模型套用和其他執行期模型相同的匯入設定（RuntimeModelInstaller.ConfigureImports）：
    /// 關閉讀寫、GPU instancing、貼圖壓縮。只處理這裡用的模型，隔離衣垂掛版要保持可讀（布料網格由它複製）。
    /// </summary>
    private static void ConfigureImport(string asset)
    {
        var importer = AssetImporter.GetAtPath(Models + asset + ".glb");
        if (importer == null) return;
        var settings = new SerializedObject(importer);
        settings.FindProperty("_readWriteEnabled").boolValue = false;
        settings.FindProperty("_texturesReadWriteEnabled").boolValue = false;
        settings.FindProperty("_enableGpuInstancing").boolValue = true;
        settings.FindProperty("_textureCompression").intValue = 50;
        if (settings.ApplyModifiedPropertiesWithoutUndo()) importer.SaveAndReimport();
    }

    private static GameObject Model(Transform parent, string asset, Vector3 rotation, float size)
    {
        if (asset == "Goggles" || asset == "ShoeCovers") ConfigureImport(asset);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Models + asset + ".glb");
        if (source == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Model";
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        go.transform.localRotation = Quaternion.Euler(rotation);
        // 等比例縮到水平最長邊 size（接近實物尺寸）
        var b = BoundsOf(go);
        go.transform.localScale *= size / Mathf.Max(b.size.x, b.size.z);
        return go;
    }

    // ── 安裝 ─────────────────────────────────────────────

    [MenuItem("Tools/Ace/Install PPE Donning Items")]
    public static void Install()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        var rig = Find("[BuildingBlock] Camera Rig").transform;
        var head = rig.Find("TrackingSpace/CenterEyeAnchor");
        var leftHand = rig.Find("TrackingSpace/LeftHandAnchor");
        var rightHand = rig.Find("TrackingSpace/RightHandAnchor");

        var headTop = Child(head, "HeadTopPosition");
        headTop.localPosition = new Vector3(0f, 0.1f, -0.02f);
        var eyes = Child(head, "EyesPosition");
        eyes.localPosition = new Vector3(0f, -0.01f, 0.08f);
        var chest = Child(rig, "ChestPosition");
        var feet = Child(rig, "FeetPosition");
        foreach (var (anchor, height, fromFloor, forward) in new[] { (chest, -0.38f, false, 0.12f), (feet, 0.15f, true, 0.12f) })
        {
            var body = anchor.GetComponent<BodyAnchor>();
            if (body == null) body = anchor.gameObject.AddComponent<BodyAnchor>();
            Set(body, "head", p => p.objectReferenceValue = head);
            Set(body, "height", p => p.floatValue = height);
            Set(body, "fromFloor", p => p.boolValue = fromFloor);
            Set(body, "forward", p => p.floatValue = forward);
        }

        var template = Find("N95");
        var group = Child(Find("Phase2").transform, "PPEItems");
        group.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        group.localScale = Vector3.one;
        // 桌上標籤（2026-11-26 桌子拿掉後不用）
        var oldLabels = group.Find("Labels");
        if (oldLabels != null) Object.DestroyImmediate(oldLabels.gameObject);
        foreach (var legacy in LegacyItems)
        {
            var old = group.Find(legacy);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
        var phase = Find("Phase2_PPEDonning").transform;

        var specs = Specs;
        var wearables = new WearableItem[specs.Length];
        for (int i = 0; i < specs.Length; i++)
        {
            var spec = specs[i];
            var old = group.Find(spec.Name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var item = Object.Instantiate(template, group);
            item.name = spec.Name;
            foreach (Transform child in item.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            Object.DestroyImmediate(item.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(item.GetComponent<MeshFilter>());
            item.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            item.transform.localScale = Vector3.one;

            var visual = Child(item.transform, "RuntimeVisual");
            var model = Model(visual, spec.Model, spec.ModelRotation, spec.Size);
            if (model == null) spec.Placeholder(visual);
            else if (spec.Tint is Color tint)
            {
                var mat = Mat(spec.Name + "_Tint", tint, 0.35f);
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
            }
            else if (spec.ClearAlpha > 0f) ApplyClear(model, spec.Name, spec.ClearAlpha);
            var bounds = BoundsOf(visual.gameObject);
            visual.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            bounds = BoundsOf(visual.gameObject);
            var box = item.GetComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            if (spec.Model == "Gloves") FlattenGloveCollider(box);
            var body = item.GetComponent<Rigidbody>();
            body.mass = 0.2f;
            body.useGravity = true;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var wearable = item.GetComponent<WearableItem>();
            Set(wearable, "OnWorn.m_PersistentCalls.m_Calls", p => p.arraySize = 0);
            Set(wearable, "targetAnchor", p => p.objectReferenceValue = spec.Anchor switch
            {
                Anchor.HeadTop => headTop, Anchor.Eyes => eyes, Anchor.Chest => chest, Anchor.Feet => feet, _ => leftHand
            });
            Set(wearable, "extraAnchors", p =>
            {
                p.arraySize = spec.Anchor == Anchor.Hands ? 1 : 0;
                if (p.arraySize == 1) p.GetArrayElementAtIndex(0).objectReferenceValue = rightHand;
            });
            Set(wearable, "requireAllAnchors", p => p.boolValue = spec.Anchor == Anchor.Hands);
            Set(wearable, "requireHeld", p => p.boolValue = true);
            Set(wearable, "hideWhenWorn", p => p.boolValue = true);
            Set(wearable, "wearDistance", p => p.floatValue = spec.Distance);
            Set(wearable, "wornLocalPosition", p => p.vector3Value = Vector3.zero);
            if (spec.Name == "PPE_Gown") InstallHangingGown(item, visual);
            wearables[i] = wearable;
        }
        // 六件重建後重新丟進器材箱（箱內物品是物理自然堆放，SupplyBoxLayout）
        SupplyBoxLayout.Repack();
        InstallSteps(phase, wearables, InstallOrderWarning(head));

        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(group.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[PpeDonningInstaller] PPE donning items installed.");
    }

    /// <summary>
    /// 2026-11-12 隔離衣改布料物理：拿起摺好的那包時換成整件隔離衣（GownHanging.glb，由 Models/prepare_hanging_gown.py 產生）
    /// 從手上垂下晃動。衣領上緣 5 cm 固定在手上，往下越遠越能擺動，衣襬最多 18 cm（保留衣服形狀，不會塌成一片）。
    /// 穿戴判定、碰撞仍是原本摺好那包的，HeldClothVisual 只換外觀。
    /// </summary>
    private static void InstallHangingGown(GameObject item, Transform restVisual)
    {
        const string path = Models + "GownHanging.glb";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return;
        var model = ClothSetup.ReadableModel(path);
        var filter = model.GetComponentInChildren<MeshFilter>(true);
        // 匯入時節點的座標轉換一起烘進網格，垂掛外觀的原點就是衣領上緣
        var bake = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
        var mesh = ClothSetup.MeshAsset(filter.sharedMesh, bake, Models + "GownHangingSim.asset", "GownHangingSim");

        var hanging = new GameObject("HangingVisual");
        hanging.transform.SetParent(item.transform, false);
        hanging.transform.localPosition = new Vector3(0f, 0.03f, 0f);
        var cloth = ClothSetup.Setup(hanging, mesh, filter.GetComponent<Renderer>().sharedMaterials,
            new Bounds(new Vector3(0f, -0.5f, 0f), new Vector3(1.2f, 1.3f, 1.2f)),
            v => v.y > -0.05f ? 0f : 0.18f * ClothSetup.Smoothstep(0.05f, 0.6f, -v.y), 0.3f, 0.2f);
        hanging.SetActive(false);

        var held = item.AddComponent<HeldClothVisual>();
        Set(held, "cloth", p => p.objectReferenceValue = cloth);
        Set(held, "restVisual", p => p.objectReferenceValue = restVisual.gameObject);
        Set(held, "hangUpright", p => p.boolValue = true);
    }

    /// <summary>Phase2 改成 開場 → 依序穿戴（一步）→ 完成。可重複執行。</summary>
    private static void InstallSteps(Transform phase, WearableItem[] wearables, TimedWarningPopup orderWarning)
    {
        var wear = phase.Find(WearStep);
        if (wear == null)
        {
            // 沿用原「髮帽」步驟物件：影片、顯示物件、上一步設定都保留（影片在場景設為 PPE_Donning.mp4，本工具不改）
            wear = phase.Find(OldItemSteps[0]);
            wear.name = WearStep;
        }
        foreach (var name in OldItemSteps.Skip(1))
        {
            var old = phase.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
        var complete = phase.Find(CompleteStep);
        if (complete == null)
        {
            complete = phase.Find("Step6_Complete");
            complete.name = CompleteStep;
        }
        var intro = phase.Find("Step0_Intro");

        var step = wear.gameObject;
        foreach (var old in step.GetComponents<WearItemHandler>()) Object.DestroyImmediate(old);
        var next = step.GetComponent<NextButtonHandler>();
        if (next != null) Object.DestroyImmediate(next);
        var handler = step.GetComponent<WearSequenceHandler>();
        if (handler == null) handler = step.AddComponent<WearSequenceHandler>();
        Set(handler, "items", p =>
        {
            p.arraySize = wearables.Length;
            for (int i = 0; i < wearables.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = wearables[i];
        });
        Set(handler, "orderWarning", p => p.objectReferenceValue = orderWarning);

        var wearStep = step.GetComponent<StepController>();
        Set(wearStep, "titleText", p => p.stringValue = "步驟 1：依序穿戴 PPE");
        Set(wearStep, "bodyText", p => p.stringValue = WearBody);
        // 原本是髮帽的語音；完整影片自帶示範，語音之後由使用者統一重新製作
        Set(wearStep, "stepAudio", p => p.objectReferenceValue = null);

        var introStep = intro.GetComponent<StepController>();
        Set(introStep, "bodyText", p => p.stringValue = IntroBody);
        // 穿戴中按上一步回到開場時，已戴上的裝備一起回到器材箱
        Set(introStep, "snapshotObjects", p =>
        {
            p.arraySize = wearables.Length;
            for (int i = 0; i < wearables.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = wearables[i].gameObject;
        });

        Set(phase.GetComponent<TutorialPhase>(), "steps", p =>
        {
            var steps = new[] { introStep, wearStep, complete.GetComponent<StepController>() };
            p.arraySize = steps.Length;
            for (int i = 0; i < steps.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = steps[i];
        });
        Set(Object.FindAnyObjectByType<CordonBoundaryMonitor>(FindObjectsInactive.Include), "entryStep",
            p => p.objectReferenceValue = wearStep);
    }

    /// <summary>順序錯誤提示面板：複製警戒區警告面板的版型，改成橘色、出現在視線略下方，避免兩個面板重疊。</summary>
    private static TimedWarningPopup InstallOrderWarning(Transform head)
    {
        const string name = "WearOrderWarningPanel";
        var template = Find("CordonWarningPanel");
        var parent = template.transform.parent;
        var old = parent.Find(name);
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var panel = Object.Instantiate(template, parent);
        panel.name = name;
        panel.GetComponentInChildren<UnityEngine.UI.Image>(true).color = new Color(0.78f, 0.35f, 0.02f, 0.92f);
        var text = panel.GetComponentInChildren<TMP_Text>(true);
        text.text = "穿戴順序不正確！";
        var popup = panel.AddComponent<TimedWarningPopup>();
        Set(popup, "text", p => p.objectReferenceValue = text);
        Set(popup, "head", p => p.objectReferenceValue = head);
        panel.SetActive(false);
        return popup;
    }
}
