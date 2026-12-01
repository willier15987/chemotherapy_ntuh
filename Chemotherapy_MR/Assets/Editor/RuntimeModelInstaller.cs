using System;
using System.Collections.Generic;
using System.Linq;
using Ace.Tutorial;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Install reviewed visual assets without replacing interactive object identities.</summary>
public static class RuntimeModelInstaller
{
    private const string Models = "Assets/Ace/Models/Optimized/";
    private const string Materials = "Assets/Ace/Mat/RuntimeModels/";
    /// <summary>摺疊抹布各層之間的錯開距離（公尺）</summary>
    private const float ClothLayerSpacing = 0.001f;
    private static TMP_FontAsset Font => UnityEngine.Object.FindAnyObjectByType<InstructionPanel>()
        .GetComponentsInChildren<TMP_Text>(true).First().font;

    private static GameObject Find(string name) => Resources.FindObjectsOfTypeAll<GameObject>()
        .First(g => g.scene.IsValid() && g.name == name);

    private static Bounds BoundsOf(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>(true)
            .Where(r => r.enabled && r is not ParticleSystemRenderer && r is not LineRenderer && r.GetComponent<TMP_Text>() == null).ToArray();
        if (renderers.Length == 0) throw new InvalidOperationException("No model renderers: " + go.name);
        var b = renderers[0].bounds;
        foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    private static GameObject Asset(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Models + name + ".glb")
        ?? throw new InvalidOperationException("Missing optimized asset " + name);

    private static void RemoveChild(GameObject root, string name)
    {
        var old = root.transform.Find(name);
        if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
    }

    private static GameObject Fit(GameObject source, Transform parent, string name, Bounds target, Quaternion rotation, bool uniform = false)
    {
        var wrapper = new GameObject(name);
        wrapper.transform.SetParent(parent, false);
        wrapper.transform.SetPositionAndRotation(Vector3.zero, rotation);
        var scale = parent.lossyScale;
        wrapper.transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
        var instance = UnityEngine.Object.Instantiate(source, wrapper.transform, false);
        instance.name = "Model";
        foreach (var c in instance.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        var b = BoundsOf(wrapper);
        var factor = uniform ? Vector3.one * (target.size.y / b.size.y)
            : new Vector3(target.size.x / b.size.x, target.size.y / b.size.y, target.size.z / b.size.z);
        wrapper.transform.localScale = Vector3.Scale(wrapper.transform.localScale, factor);
        b = BoundsOf(wrapper);
        wrapper.transform.position += target.center - b.center;
        return wrapper;
    }

    private static void FitCollider(BoxCollider collider, Bounds world)
    {
        var local = new Bounds(collider.transform.InverseTransformPoint(world.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var corner = world.center + Vector3.Scale(world.extents,
                new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            local.Encapsulate(collider.transform.InverseTransformPoint(corner));
        }
        collider.center = local.center;
        collider.size = local.size;
    }

    private static void Reference(Component component, string field, UnityEngine.Object value)
    {
        var so = new SerializedObject(component);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedProperties();
    }

    private static void References(Component component, string field, IEnumerable<UnityEngine.Object> values)
    {
        var items = values.ToArray();
        var so = new SerializedObject(component);
        var array = so.FindProperty(field);
        array.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        so.ApplyModifiedProperties();
    }

    private static TMP_Text Label(Transform parent, string name, string content, Vector3 localPosition, Quaternion rotation, Vector2 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = rotation;
        var text = go.AddComponent<TextMeshPro>();
        text.font = Font;
        text.text = content;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.black;
        text.enableAutoSizing = true;
        text.fontSizeMin = 0.05f;
        text.fontSizeMax = 0.6f;
        text.rectTransform.sizeDelta = size;
        return text;
    }

    private static Material ClothMaterial(string name, Material source, Color tint)
    {
        var path = Materials + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(source); AssetDatabase.CreateAsset(mat, path); }
        mat.CopyPropertiesFromMaterial(source);
        foreach (var property in new[] { "baseColorFactor", "_BaseColorFactor", "_BaseColor", "_Color" })
            if (mat.HasProperty(property)) mat.SetColor(property, source.GetColor(property) * tint);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void InstallCloths()
    {
        var source = Asset("FoldedCloth");
        var filter = source.GetComponentInChildren<MeshFilter>(true);
        var bounds = BoundsOf(source);
        var meshPath = Models + "FoldedClothUnit.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (mesh == null)
        {
            if (!filter.sharedMesh.isReadable)
            {
                var importer = AssetImporter.GetAtPath(Models + "FoldedCloth.glb");
                var settings = new SerializedObject(importer);
                settings.FindProperty("_readWriteEnabled").boolValue = true;
                settings.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();
                source = Asset("FoldedCloth");
                filter = source.GetComponentInChildren<MeshFilter>(true);
                bounds = BoundsOf(source);
            }
            mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
            mesh.name = "FoldedClothUnit";
            var matrix = Matrix4x4.Scale(new Vector3(1f / bounds.size.x, 1f / bounds.size.y, 1f / bounds.size.z))
                * Matrix4x4.Translate(-bounds.center) * filter.transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var normalMatrix = matrix.inverse.transpose;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
            for (int i = 0; i < normals.Length; i++) normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            AssetDatabase.CreateAsset(mesh, meshPath);
        }
        var baseMaterial = source.GetComponentInChildren<Renderer>(true).sharedMaterial;
        var dry = ClothMaterial("ClothDry", baseMaterial, Color.white);
        var wet = ClothMaterial("ClothWet", baseMaterial, new Color(0.60f, 0.76f, 0.90f, 1f));
        var bleach = ClothMaterial("ClothBleach", baseMaterial, new Color(0.88f, 0.92f, 0.55f, 1f));
        // 2026-11-12 使用者要求抹布拿在手上「摺著但變軟」：中間 4 cm 不動、往外到邊角下垂約 2.2 cm，
        // 手移動、翻轉時邊角甩動，放下恢復平整（HeldClothDroop）。原本用 Unity Cloth，但摺疊布是 5 片
        // 互不相連的布層疊成的，逐頂點模擬會各層各自擺動、看起來像碎掉，所以改成整塊平滑彎曲。
        // 外觀物件名稱不變（倒水步驟以它為目標換材質）；碰撞、抓取、擦拭判定仍在根物件。
        foreach (var name in new[] { "cloth", "cloth2" })
        {
            var root = Find(name);
            var visual = root.GetComponentsInChildren<Renderer>(true)
                .First(r => r.gameObject != root && r.GetComponent<TMP_Text>() == null).gameObject;
            // 換掉 Renderer 元件前先記下場景裡指向它的條件（擦拭前「已沾濕」），換完改指向新的
            var oldRenderer = visual.GetComponent<Renderer>();
            var wetConditions = Resources.FindObjectsOfTypeAll<ItemWetCondition>()
                .Where(c => c.gameObject.scene.IsValid() &&
                            new SerializedObject(c).FindProperty("targetRenderer").objectReferenceValue == oldRenderer)
                .ToArray();
            visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            // 根物件是非等比縮放的方塊（17×1.7×17 cm）；外觀抵銷成世界縮放 1、網格改用公尺，下垂距離才是真實公尺
            var scale = root.transform.lossyScale;
            visual.transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            // 5 片層疊的布依高度錯開 1 mm：底面重疊處不再搶深度（邊緣黑線、閃爍）
            var droopMesh = ClothSetup.MeshAsset(mesh, Matrix4x4.Scale(scale), Models + "FoldedClothSim.asset", "FoldedClothSim",
                m => ClothSetup.SpreadIslands(m, ClothLayerSpacing));

            var oldHeld = root.GetComponent<HeldClothVisual>();
            if (oldHeld != null) UnityEngine.Object.DestroyImmediate(oldHeld);
            var oldCloth = visual.GetComponent<Cloth>();
            if (oldCloth != null) UnityEngine.Object.DestroyImmediate(oldCloth);
            var skinned = visual.GetComponent<SkinnedMeshRenderer>();
            if (skinned != null) UnityEngine.Object.DestroyImmediate(skinned);
            var visualFilter = visual.GetComponent<MeshFilter>();
            if (visualFilter == null) visualFilter = visual.AddComponent<MeshFilter>();
            visualFilter.sharedMesh = droopMesh;
            var renderer = visual.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = dry;
            foreach (var condition in wetConditions) Reference(condition, "targetRenderer", renderer);

            var droop = root.GetComponent<HeldClothDroop>();
            if (droop == null) droop = root.AddComponent<HeldClothDroop>();
            Reference(droop, "target", visualFilter);
        }
        foreach (var handler in Resources.FindObjectsOfTypeAll<PourOnTargetHandler>())
        {
            if (!handler.gameObject.scene.IsValid()) continue;
            var so = new SerializedObject(handler);
            var target = so.FindProperty("target").objectReferenceValue as GameObject;
            if (target == null || !(target.name.StartsWith("cloth") || target.name.StartsWith("clothe"))) continue;
            so.FindProperty("dryMaterial").objectReferenceValue = dry;
            so.FindProperty("wetMaterial").objectReferenceValue = target.transform.parent.name == "cloth2" ? bleach : wet;
            so.ApplyModifiedProperties();
        }
    }

    private static void InstallSigns()
    {
        foreach (var name in new[] { "banner sign toxic", "banner sign toxic (1)" })
        {
            var root = Find(name);
            RemoveChild(root, "RuntimeVisual");
            var oldRenderer = root.GetComponent<Renderer>();
            var oldBounds = oldRenderer.bounds;
            var visual = Fit(Asset("WarningSign"), root.transform, "RuntimeVisual", oldBounds, root.transform.rotation, true);
            oldRenderer.enabled = false;
            var bounds = BoundsOf(visual);
            var box = root.GetComponent<BoxCollider>();
            if (box == null) box = root.AddComponent<BoxCollider>();
            foreach (var collider in root.GetComponents<Collider>()) if (collider != box) collider.enabled = false;
            FitCollider(box, bounds);
            foreach (var behaviour in root.GetComponents<MonoBehaviour>())
            {
                var so = new SerializedObject(behaviour);
                var colliders = so.FindProperty("_colliders");
                if (colliders == null || !colliders.isArray) continue;
                colliders.arraySize = 1;
                colliders.GetArrayElementAtIndex(0).objectReferenceValue = box;
                so.ApplyModifiedProperties();
            }
            // Place labels in world-sized space to avoid the legacy object's 0.3 scale.
            var labelRoot = new GameObject("WarningLabels");
            labelRoot.transform.SetParent(visual.transform, false);
            labelRoot.transform.position = bounds.center;
            labelRoot.transform.rotation = root.transform.rotation;
            var s = labelRoot.transform.lossyScale;
            labelRoot.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "WarningBoard";
            board.transform.SetParent(labelRoot.transform, false);
            board.transform.localPosition = new Vector3(0f, 0.005f, -0.04f);
            board.transform.localScale = new Vector3(0.165f, 0.10f, 0.005f);
            UnityEngine.Object.DestroyImmediate(board.GetComponent<Collider>());
            var boardPath = Materials + "WarningBoard.mat";
            var boardMaterial = AssetDatabase.LoadAssetAtPath<Material>(boardPath);
            if (boardMaterial == null)
            {
                boardMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                boardMaterial.color = new Color(1f, 0.84f, 0.16f);
                boardMaterial.enableInstancing = true;
                AssetDatabase.CreateAsset(boardMaterial, boardPath);
            }
            board.GetComponent<Renderer>().sharedMaterial = boardMaterial;
            for (int side = -1; side <= 1; side += 2)
                Label(labelRoot.transform, "Warning_" + side, "化療藥品溢灑\n請勿靠近",
                    new Vector3(0f, 0.005f, -0.04f + side * 0.003f), Quaternion.Euler(0f, side > 0 ? 180f : 0f, 0f), new Vector2(0.15f, 0.08f));
        }
    }

    private static void InstallBoxAndBottle()
    {
        var box = Find("Container");
        RemoveChild(box, "RuntimeVisual");
        var old = box.GetComponent<Renderer>();
        Fit(Asset("SpillKit"), box.transform, "RuntimeVisual", old.bounds, Quaternion.identity);
        old.enabled = false;
        // 漂白錠罐：2026-11-18 起用使用者提供的模型（院內標籤，已印「漂白錠」不再另加文字）與錠片掉落特效
        var bottle = Find("bleach");
        bottle.GetComponent<Renderer>().enabled = false;
        bottle.transform.Find("top").GetComponent<Renderer>().enabled = false;
        BleachBottleInstaller.Install(bottle);
        SupplyBoxLayout.Configure(box);
    }

    private static void StateOnStep(StepController step, ModelStateController controller, int state)
    {
        var lifecycle = step.GetComponent<StepModelState>();
        if (lifecycle == null) lifecycle = step.gameObject.AddComponent<StepModelState>();
        Reference(lifecycle, "target", controller);
        var so = new SerializedObject(lifecycle);
        so.FindProperty("state").intValue = state;
        so.ApplyModifiedProperties();
    }

    private static void InstallBags()
    {
        var body = Find("DeskTrashBin");
        foreach (var renderer in body.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        RemoveChild(body, "RuntimeBagStates");
        var statesRoot = new GameObject("RuntimeBagStates");
        statesRoot.transform.SetParent(body.transform, false);
        var asset = Asset("WasteBags");
        // 學員把摺好的袋子放到 WasteBag_placeZone 後才顯示整組袋子，所以袋子中心跟著放置區（2026-11-09 使用者要求）
        var zone = Find("WasteBag_placeZone").transform.position;
        var center = new Vector3(zone.x, 0.322f, zone.z);
        var states = new List<GameObject>();
        foreach (var name in new[] { "DoubleOpen", "InnerSealed", "Closed" })
        {
            var source = asset.transform.Find(name);
            if (source == null) throw new InvalidOperationException("Missing bag state " + name);
            var dimensions = name == "Closed" ? new Vector3(0.34f, 0.48f, 0.29f) : new Vector3(0.48f, 0.64f, 0.36f);
            var bounds = new Bounds(new Vector3(center.x, 0.002f + dimensions.y * 0.5f, center.z), dimensions);
            states.Add(Fit(source.gameObject, statesRoot.transform, name, bounds, Quaternion.Euler(0f, 180f, 0f)));
        }
        var controller = body.GetComponent<ModelStateController>();
        if (controller == null) controller = body.AddComponent<ModelStateController>();
        References(controller, "states", states);
        var walls = new List<Collider>();
        var names = new[] { "front", "back", "left", "rigt" };
        for (int i = 0; i < names.Length; i++)
        {
            var collider = body.transform.Find(names[i]).GetComponent<BoxCollider>();
            var c = new Vector3(center.x, 0.322f, center.z);
            var size = new Vector3(0.48f, 0.64f, 0.01f);
            if (i < 2) c.z += i == 0 ? -0.18f : 0.18f;
            else { c.x += i == 2 ? -0.24f : 0.24f; size = new Vector3(0.01f, 0.64f, 0.36f); }
            FitCollider(collider, new Bounds(c, size));
            walls.Add(collider);
        }
        var closed = body.GetComponent<BoxCollider>();
        FitCollider(closed, BoundsOf(states[2]));
        References(controller, "openColliders", walls);
        Reference(controller, "closedCollider", closed);
        foreach (var behaviour in body.GetComponents<MonoBehaviour>())
        {
            var so = new SerializedObject(behaviour);
            if (so.FindProperty("_colliders") is { isArray: true })
                References(behaviour, "_colliders", walls.Cast<UnityEngine.Object>().Append(closed));
        }
        controller.ShowState(0);
        RemoveChild(body, "WasteOpening");
        var opening = new GameObject("WasteOpening");
        opening.transform.SetParent(body.transform, false);
        opening.transform.position = new Vector3(center.x, 0.50f, center.z);
        foreach (var handler in Resources.FindObjectsOfTypeAll<DisposeItemHandler>())
        {
            if (!handler.gameObject.scene.IsValid() || handler.name == "Step7_DisposeBag") continue;
            Reference(handler, "wasteBagTarget", opening.transform);
        }
        var packed = Find("bag");
        RemoveChild(packed, "RuntimeVisual");
        var packedRenderer = packed.GetComponent<Renderer>();
        Fit(asset.transform.Find("Open").gameObject, packed.transform, "RuntimeVisual", packedRenderer.bounds, Quaternion.Euler(0f, 180f, 0f));
        packedRenderer.enabled = false;
        foreach (var step in Resources.FindObjectsOfTypeAll<StepController>())
        {
            if (!step.gameObject.scene.IsValid()) continue;
            if (step.transform.parent.name == "Phase6_FinalCleanup")
            {
                int index = int.Parse(step.name.Split('_')[0].Substring(4));
                StateOnStep(step, controller, index < 4 ? 0 : index < 7 ? 1 : 2);
            }
            else if (step.name == "Step0_Intro" || step.name == "Step1_PlaceItems")
                StateOnStep(step, controller, 0);
        }
    }

    private static Material PadMaterial(string name, Color color, float smoothness)
    {
        var path = Materials + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>
    /// 看護墊：使用者原檔 40×70 cm（公分單位）由 Models/prepare_absorbent_pad.py 縮成原本場景看護墊的 17×17 cm，
    /// 放回器材箱原格位。模型沒有 UV，乾／濕用純色材質，只有吸收層會變濕。
    /// </summary>
    private static void InstallPad()
    {
        var pad = Find("pad");
        var label = pad.GetComponentsInChildren<TMP_Text>(true).First().transform;
        label.SetParent(pad.transform, true);
        RemoveChild(pad, "pad_sim");
        RemoveChild(pad, "RuntimeVisual");
        var wrapper = new GameObject("RuntimeVisual").transform;
        wrapper.SetParent(pad.transform, false);
        var s = pad.transform.lossyScale;
        wrapper.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        var visual = (GameObject)PrefabUtility.InstantiatePrefab(Asset("AbsorbentPad"), wrapper);
        PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        visual.name = "Model";

        // 純白在場景燈光下會過曝、看不出壓紋，乾墊用淺灰白；濕墊再深一階並提高光澤。
        var dry = PadMaterial("PadDry", new Color(0.80f, 0.83f, 0.86f), 0.2f);
        var wet = PadMaterial("PadWet", new Color(0.55f, 0.64f, 0.75f), 0.65f);
        var backing = PadMaterial("PadBacking", new Color(0.30f, 0.55f, 0.80f), 0.45f);
        var absorbent = visual.transform.Find("Absorbent");
        absorbent.GetComponent<Renderer>().sharedMaterial = dry;
        visual.transform.Find("Backing").GetComponent<Renderer>().sharedMaterial = backing;

        // 碰撞維持原本看護墊的 1.7 cm 厚（底面對齊外觀），抓取與倒水射線判定不變。
        var bounds = BoundsOf(visual);
        bounds.SetMinMax(bounds.min, new Vector3(bounds.max.x, bounds.min.y + 0.017f, bounds.max.z));
        var box = pad.GetComponent<BoxCollider>();
        FitCollider(box, bounds);
        SupplyBoxLayout.Repack();
        bounds = BoundsOf(visual);
        label.position = new Vector3(bounds.center.x, bounds.max.y + 0.001f, bounds.center.z);

        foreach (var handler in Resources.FindObjectsOfTypeAll<PourOnTargetHandler>())
        {
            if (!handler.gameObject.scene.IsValid()) continue;
            var so = new SerializedObject(handler);
            if (so.FindProperty("targetCollider").objectReferenceValue is not Collider c || c.gameObject != pad) continue;
            so.FindProperty("target").objectReferenceValue = absorbent.gameObject;
            so.FindProperty("targetCollider").objectReferenceValue = box;
            so.FindProperty("dryMaterial").objectReferenceValue = dry;
            so.FindProperty("wetMaterial").objectReferenceValue = wet;
            so.ApplyModifiedProperties();
        }
        foreach (var condition in Resources.FindObjectsOfTypeAll<ItemWetCondition>())
        {
            if (!condition.gameObject.scene.IsValid()) continue;
            var wipe = condition.GetComponent<WipeZoneHandler>();
            if (wipe == null || new SerializedObject(wipe).FindProperty("requiredWiper").objectReferenceValue != pad) continue;
            Reference(condition, "targetRenderer", absorbent.GetComponent<Renderer>());
            Reference(condition, "wetMaterial", wet);
        }
    }

    private static void ConfigureImports()
    {
        foreach (var path in System.IO.Directory.GetFiles(Models, "*.glb"))
        {
            var importer = AssetImporter.GetAtPath(path);
            var settings = new SerializedObject(importer);
            settings.FindProperty("_readWriteEnabled").boolValue = false;
            settings.FindProperty("_texturesReadWriteEnabled").boolValue = false;
            settings.FindProperty("_enableGpuInstancing").boolValue = true;
            settings.FindProperty("_textureCompression").intValue = 50;
            if (settings.ApplyModifiedPropertiesWithoutUndo()) importer.SaveAndReimport();
        }
    }

    // 2026-11-06 實機破圖：水瓶瓶身／瓶蓋／液體都是單一 submesh 卻掛三個材質，同一面重畫三次
    // （透明層疊色、液體換色只換到第一層看不出來）；標籤和瓶身表面幾乎重合會閃；
    // 漂白錠罐原檔材質是透明且不寫深度，瓶蓋內側透出來像破洞。
    private static void InstallBottleMaterials()
    {
        var glass = LitMaterial("BottleGlass", new Color(0.92f, 0.95f, 0.97f, 0.18f), 0.85f, true);
        var cap = LitMaterial("BottleCap", new Color(0.06f, 0.074f, 0.273f, 1f), 0.5f, false);
        foreach (var name in new[] { "fiji water bottle", "fiji water bottle 2" })
        {
            var root = Find(name).transform;
            root.GetComponent<Renderer>().sharedMaterials = new[] { glass };
            root.Find("water bottle cap").GetComponent<Renderer>().sharedMaterials = new[] { cap };
            var water = root.Find("water").GetComponent<Renderer>();
            water.sharedMaterials = new[] { water.sharedMaterials[0] };
            // 標籤半徑和瓶身只差 0.2 mm，往外推約 0.8 mm 讓深度分得開
            root.Find("Label").localScale = new Vector3(1.02f, 1f, 1.02f);
        }
        // liquid.shadergraph 已改為不透明＋Alpha Clip（alpha 本來就只有 0／1）：寫入深度後，
        // 不會再和瓶身玻璃、器材箱壁等透明物件隨視角互換前後。佇列交回 shader 決定。
        foreach (var path in new[] { "Assets/Ace/shader/liquid_shader.mat", "Assets/Ace/shader/liquid_shader 1.mat" })
        {
            var liquid = AssetDatabase.LoadAssetAtPath<Material>(path);
            liquid.SetFloat("_QueueOffset", 0f);
            liquid.renderQueue = -1;
            EditorUtility.SetDirty(liquid);
        }

        // 漂白錠罐材質來自模型本身（BleachTabletBottle.glb：白色塑膠＋院內標籤），不再套 BleachFlask（2026-11-18）

        // 漂白水抹布：濕布該有的深色＋光澤，色相偏暖的橄欖綠，和清水濕布的偏藍深綠區分。
        // 2026-11-06 曾改亮黃色，使用者認為濕抹布不會是那個顏色（2026-11-09）
        var bleachCloth = AssetDatabase.LoadAssetAtPath<Material>(Materials + "ClothBleach.mat");
        bleachCloth.SetColor("baseColorFactor", new Color(0.36f, 0.47f, 0.22f, 1f));
        bleachCloth.SetFloat("roughnessFactor", 0.35f);
        EditorUtility.SetDirty(bleachCloth);
    }

    private static Material LitMaterial(string name, Color color, float smoothness, bool transparent)
    {
        var path = Materials + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Surface", transparent ? 1f : 0f);
        mat.SetFloat("_Blend", 0f);
        BaseShaderGUI.SetMaterialKeywords(mat);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 2026-11-11 使用者提供警戒帶捲模型 CautionTapeRoll.glb（直立，高 15.3 cm），取代借用的醫療膠帶 TapeMedical。
    // 依原尺寸使用。根物件原本是非等比縮放的方塊（碰撞用），改回等比 1 再貼合 BoxCollider；
    // 根物件位置＝碰撞中心（警戒帶的線接在這裡），重新丟進器材箱（SupplyBoxLayout，2026-11-26 起桌子拿掉）。
    // CordonSystem 在 Awake 讀根物件位置當原位，reel_placeZone 與掉落回復點 ReelRecoveryPoint 由 SupplyBoxLayout 對齊。可重複執行。
    private static void InstallReel()
    {
        var reel = Find("reel");
        var root = reel.transform;
        RemoveChild(reel, "TapeMedical");
        RemoveChild(reel, "RuntimeVisual");
        root.localScale = Vector3.one;

        var visual = new GameObject("RuntimeVisual").transform;
        visual.SetParent(root, false);
        var model = UnityEngine.Object.Instantiate(Asset("CautionTapeRoll"), visual, false);
        model.name = "Model";
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        visual.position += root.position - BoundsOf(visual.gameObject).center;
        FitCollider(reel.GetComponent<BoxCollider>(), BoundsOf(visual.gameObject));

        // 2026-11-12 曾在撤除時把繩捲換成「警戒帶末端」外觀；2026-11-18 使用者更正收線一開始就拿繩捲，移除舊物件
        RemoveChild(reel, "TapeEndVisual");
        SupplyBoxLayout.Repack();
    }

    [MenuItem("Tools/Ace/Install Soft Wiping Cloths")]
    public static void InstallClothsOnly()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before installing models.");
        InstallCloths();
        // InstallCloths 會把 ClothBleach 算回基本色，使用者選定的深橄欖綠在這裡套用（與完整安裝順序相同）
        InstallBottleMaterials();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[RuntimeModelInstaller] Wiping cloths now droop softly while held.");
    }

    [MenuItem("Tools/Ace/Install Caution Tape Roll")]
    public static void InstallReelOnly()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before installing models.");
        ConfigureImports();
        InstallReel();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[RuntimeModelInstaller] Caution tape roll installed.");
    }

    [MenuItem("Tools/Ace/Fix Bottle And Cloth Materials")]
    public static void InstallBottleMaterialsOnly()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before installing models.");
        InstallBottleMaterials();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[RuntimeModelInstaller] Bottle and cloth materials fixed.");
    }

    [MenuItem("Tools/Ace/Install Absorbent Pad Model")]
    public static void InstallPadOnly()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before installing models.");
        System.IO.Directory.CreateDirectory(Materials);
        AssetDatabase.Refresh();
        ConfigureImports();
        InstallPad();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[RuntimeModelInstaller] Absorbent pad installed; scene ready for verification.");
    }

    [MenuItem("Tools/Ace/Install Reviewed Runtime Models")]
    public static void Install()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before installing models.");
        System.IO.Directory.CreateDirectory(Materials);
        AssetDatabase.Refresh();
        InstallCloths();
        InstallSigns();
        InstallBoxAndBottle();
        InstallBags();
        InstallPad();
        InstallBottleMaterials();
        ConfigureImports();
        InstallReel();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[RuntimeModelInstaller] Reviewed models installed; scene ready for verification.");
    }
}
