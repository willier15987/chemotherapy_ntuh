using System;
using System.Linq;
using Ace.Tutorial;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Phase2 PPE 穿戴改為實際拿取穿上：建立五件穿戴物與身體錨點，五項合併成一個依序穿戴步驟（WearSequenceHandler，影片保留示範）。
/// 髮帽、手套用 Models/Optimized 的模型；護目鏡、隔離衣、鞋套若有 Goggles／Gown／ShoeCovers.glb 就改用模型，
/// 否則用簡易替代外觀，之後放入模型重跑即可替換。脫除步驟不在此處理。
/// </summary>
public static class PpeDonningInstaller
{
    private const string Models = "Assets/Ace/Models/Optimized/";
    private const string Materials = "Assets/Ace/Mat/RuntimeModels/";
    // 桌子左側、器材箱旁（箱蓋朝桌面前端打開，佔用 x -1.29 以東），學員從桌子南側（警戒線外）伸手可及。
    // 依 Specs 順序（髮帽、護目鏡、隔離衣、鞋套、手套）。手套整排最寬放最前排；髮帽約 20 cm 高，
    // 放最後排才不會擋住其他標籤。每排之間留約 3.5 cm 給貼在物品南側的標籤。
    private static readonly Vector2[] Slots =
    {
        new(-1.385f, 0.70f), new(-1.54f, 0.47f), new(-1.54f, 0.665f), new(-1.385f, 0.485f), new(-1.465f, 0.26f)
    };

    private enum Anchor { HeadTop, Eyes, Chest, Feet, Hands }

    // 2026-11-10 使用者要求：示範影片改為從頭到尾一支，五項合併成一個步驟，依序穿戴才前進；
    // 順序錯誤時戴不上，並跳出提示與提示音（WearSequenceHandler）。舊的五個步驟物件由此刪除。
    private const string WearStep = "Step1_DonPPE";
    private const string CompleteStep = "Step2_Complete";
    private static readonly string[] OldItemSteps = { "Step1_HairCap", "Step2_Goggles", "Step3_Gown", "Step4_ShoeCovers", "Step5_Gloves" };

    private class Spec
    {
        public string Name, Label, Model;
        public Anchor Anchor;
        public float Distance;
        // 模型等比例縮到水平最長邊（公尺）；方塊替代外觀不受影響
        public float Size = 0.14f;
        public Func<Transform, GameObject> Placeholder;
        public Vector3 ModelRotation;
    }

    private static Spec[] Specs => new[]
    {
        // 2026-11-06 使用者反映髮帽、手套比實物小：髮帽改 22 cm（戴上時的蓬鬆帽寬），手套一雙並排 28 cm（單隻約 25 cm 長）。
        // 物品變大後判定點（物品底部中心）離手／頭頂較遠，判定距離略放寬。
        new Spec { Name = "PPE_HairCap", Label = "髮帽", Model = "HairCap", Anchor = Anchor.HeadTop, Distance = 0.2f, Size = 0.22f },
        new Spec { Name = "PPE_Goggles", Label = "護目鏡", Model = "Goggles", Anchor = Anchor.Eyes, Distance = 0.15f, Placeholder = Goggles },
        new Spec { Name = "PPE_Gown", Label = "隔離衣", Model = "Gown", Anchor = Anchor.Chest, Distance = 0.28f, Placeholder = Gown },
        new Spec { Name = "PPE_ShoeCovers", Label = "鞋套", Model = "ShoeCovers", Anchor = Anchor.Feet, Distance = 0.35f, Placeholder = ShoeCovers },
        new Spec { Name = "PPE_Gloves", Label = "手套", Model = "Gloves", Anchor = Anchor.Hands, Distance = 0.22f,
            Size = 0.28f, ModelRotation = new Vector3(-90f, 0f, 0f) },
    };

    private const string IntroBody =
        "請在線外依序穿戴，不可跳步：\n髮帽→護目鏡→防水隔離衣→鞋套→雙層手套。\n裝備在桌子左側（器材箱旁），順序錯誤將無法穿上。";
    // 穿戴中不再列出順序，只顯示件數（WearSequenceHandler 寫入進度列）。
    // 兩行＋進度列已是主面板上限（字級 9.3），再多一行會溢出
    private const string WearBody =
        "依開場順序（可對照影片），逐件拿到對應部位穿上。\n手套一手拿著套到另一隻手；順序錯誤無法穿上。";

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

    private static Material Mat(string name, Color color, float smoothness)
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

    private static GameObject Model(Transform parent, string asset, Vector3 rotation, float size)
    {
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
        var labels = Child(group, "Labels");
        foreach (Transform old in labels.Cast<Transform>().ToArray()) Object.DestroyImmediate(old.gameObject);
        float deskTop = Find("DeskSurface").GetComponent<Collider>().bounds.max.y;
        var font = Object.FindAnyObjectByType<InstructionPanel>().GetComponentsInChildren<TMP_Text>(true).First().font;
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
            if (Model(visual, spec.Model, spec.ModelRotation, spec.Size) == null) spec.Placeholder(visual);
            var bounds = BoundsOf(visual.gameObject);
            visual.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            bounds = BoundsOf(visual.gameObject);
            var box = item.GetComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            item.transform.position = new Vector3(Slots[i].x, deskTop + 0.002f, Slots[i].y);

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

            var label = new GameObject("Label_" + spec.Label);
            label.transform.SetParent(labels, false);
            label.transform.SetPositionAndRotation(
                new Vector3(Slots[i].x, deskTop + 0.001f, Slots[i].y - bounds.extents.z - 0.018f), Quaternion.Euler(90f, 0f, 0f));
            var text = label.AddComponent<TextMeshPro>();
            text.font = font;
            text.text = spec.Label;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.black;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.05f;
            text.fontSizeMax = 0.3f;
            text.rectTransform.sizeDelta = new Vector2(0.14f, 0.028f);
            wearables[i] = wearable;
        }
        InstallSteps(phase, wearables, InstallOrderWarning(head));

        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(group.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[PpeDonningInstaller] PPE donning items installed.");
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
        // 穿戴中按上一步回到開場時，已戴上的裝備一起回到桌上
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
