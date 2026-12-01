using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ace.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 地上的器材箱與箱內物品（2026-11-26 使用者要求：拿掉桌子，所有物品一開始都在箱子裡）。
/// 2026-11-27 使用者：箱子太大、物品穿模，改成物品自然堆在箱子裡——在編輯器裡用物理把物品一件件丟進箱子，
/// 停穩後的位置存進場景，開場就是靜止的一堆。
///
/// - 箱子是上寬下窄的收納箱：碰撞是底板＋四塊依箱身網格量出斜度的薄方塊，和外觀的斜牆一致，不會穿模。
///   （原本用箱口大小的直牆，箱底比箱口每邊窄 6 cm，靠牆的物品下半部穿出箱壁；
///   改用箱身網格當非凸 MeshCollider 時，箱壁是內外兩層薄面，靠在斜牆上的物品一直抖、偶爾滑動 2 cm）
/// - 箱子在警戒線西緣（x −0.45）外，東側箱口離線 4.5 cm。Phase3／4 器材丟在靠線的東側一條（線內伸手可及），
///   Phase1／2／6 的物品丟在其餘西側（線外拿）。
/// - 每件有大概的落點（箱底比例座標）＋幾公分亂數偏移、亂數轉向與少許傾斜，從正下方那堆的高度上 2 cm 放手，
///   看起來是隨手放進去的，但不會卡成直立或疊太高（全部從高處亂丟試過：手套卡成直立、髮帽架在警示牌上，高出箱口 15 cm）。
/// - 雙層（2026-12-01 使用者要求：東西壓在下面拿不出來——非本步驟的物品拿不起來，壓在要用的東西上就卡住）：
///   - 北牆：警示牌立著（24 cm 高，放中間會變成架子）；繩捲立在東側瓶罐那排。Phase1 要用，什麼都不壓在上面。
///   - 下層（箱底）：Phase3／4 器材在靠線的東側一條（線內伸手可及），Phase6 新手套在西側。
///   - 上層：Phase2 的 PPE（後穿的在下面）與 N95 鋪在下層上面。Phase2 結束時上層都拿走了，下層整個露出來。
/// - 規則「先用到的不能被晚用到的壓住」由 <see cref="CheckNothingBuried"/> 檢查：用到的先後由教案步驟自動算，
///   往下打射線看每件上面壓著什麼。
/// - 物品擺位的唯一來源：PPE、模型安裝工具換完外觀後呼叫 <see cref="Repack"/> 重新丟一次。
/// 可重複執行；固定亂數種子，每次結果相同。丟完檢查物品都停穩在箱內、沒有被壓住，不符就報錯。
/// </summary>
public static class SupplyBoxLayout
{
    // 箱口外緣（世界座標）
    private const float EastRimX = -0.495f;
    private const float SizeX = 0.68f, SizeZ = 0.88f, Height = 0.30f, CenterZ = 1.0f;
    // 箱身網格量到的：內底高度、箱壁厚度（由外緣往內）；碰撞方塊厚度
    private const float InnerFloorY = 0.007f, WallThickness = 0.006f, ColliderThickness = 0.03f;
    private const int Seed = 20261127;
    // 每件丟下後先模擬這麼久再丟下一件，避免剛生成時互相重疊
    private const float DropInterval = 0.4f;
    private const float MaxSettleTime = 12f;
    // 剛體睡著不代表停穩（斜靠著的物品會在睡眠門檻下慢慢滑）：反覆喚醒再模擬，兩輪間位移都小於這個值才算停穩。
    // 每次喚醒本來就會有 0.5～1.6 mm 的接觸微調後再睡著，門檻不能比這小
    private const float SettledShift = 0.003f;
    private const float WakeRound = 2f;
    private const int MaxWakeRounds = 8;
    // 落點亂數偏移（公尺）、指定方向時的轉向偏移（度）、平放時的傾斜（度）
    private const float Jitter = 0.025f, YawJitter = 15f, Tilt = 5f;
    // 從正下方那堆的頂端上方多高放手
    private const float DropGap = 0.02f;
    // 被晚用到的物品蓋住多少比例（由上往下的射線先打到別人）就算壓住；邊緣稍微重疊不算
    private const float MaxBuried = 0.1f;

    private enum Pose { Flat, Lying, Upright }

    private readonly struct Drop
    {
        public readonly string Path;
        public readonly Vector2 Target; // 箱底比例座標：x 0＝西牆、1＝東牆（靠警戒線）；y 0＝南、1＝北
        public readonly Pose Pose;
        public readonly float? Yaw;     // null＝任意方向（小東西）；大件指定方向才排得下
        public readonly float Jitter;   // 落點亂數偏移；北牆一排排得很緊的用小一點

        public Drop(string path, float u, float v, Pose pose = Pose.Flat, float? yaw = null, float jitter = SupplyBoxLayout.Jitter)
        {
            Path = path;
            Target = new Vector2(u, v);
            Pose = pose;
            Yaw = yaw;
            Jitter = jitter;
        }
    }

    // 放入順序（先放的在下面）
    private static readonly Drop[] Drops =
    {
        // 北牆一排：兩張警示牌立著、牌面朝南，加上東北角的水瓶 2 幾乎佔滿箱底寬度（間隙 1～2 cm），偏移給小一點，
        // 否則後放的牌子會疊在前一張上面掉下來倒向一邊
        new("Phase1/banner sign toxic (1)", 0.19f, 0.88f, Pose.Upright, 0f, 0.003f),
        new("Phase1/banner sign toxic", 0.64f, 0.88f, Pose.Upright, 0f, 0.003f),
        // 東側最靠線一排（南 → 北）：水瓶 1、漂白錠、繩捲、水瓶 2，都立著；繩捲 Phase1 就拿走，上面不放東西。
        // 瓶子躺著會滾到西側離線 44 cm 的地方，線內拿不太到，所以立著放（底部加平底，見 FlatBase）
        new("Phase1/Cordon/reel", 0.93f, 0.56f, Pose.Upright, 0f),
        new("Phase3/placeObjs/Container/fiji water bottle 2", 0.935f, 0.74f, Pose.Upright, jitter: 0.003f),
        // 下層西側：新手套（Phase6）
        new("Phase2/PPEItems/PPE_NewGloves", 0.25f, 0.52f, yaw: 0f),
        // 下層東側（靠線）：三塊布墊沿南北排，瓶罐在最靠線那排；晚用到的先放
        new("Phase3/placeObjs/Container/cloth2", 0.67f, 0.58f, yaw: 0f),
        new("Phase3/placeObjs/Container/bleach", 0.93f, 0.38f, Pose.Upright),
        new("Phase3/placeObjs/Container/cloth", 0.67f, 0.38f, yaw: 0f),
        new("Phase3/placeObjs/Container/fiji water bottle", 0.93f, 0.16f, Pose.Upright),
        new("Phase3/placeObjs/Container/pad", 0.67f, 0.14f, yaw: 0f),
        new("Phase3/placeObjs/Container/bag", 0.76f, 0.08f),
        // 上層：PPE 後穿的先放（外層手套 → 髮帽），最後 N95
        new("Phase2/PPEItems/PPE_OuterGloves", 0.25f, 0.18f, yaw: 0f),
        new("Phase2/PPEItems/PPE_InnerGloves", 0.25f, 0.52f, yaw: 0f),
        new("Phase2/PPEItems/PPE_ShoeCovers", 0.67f, 0.45f),
        new("Phase2/PPEItems/PPE_Gown", 0.66f, 0.16f, yaw: 0f),
        new("Phase2/PPEItems/PPE_Goggles", 0.67f, 0.60f),
        new("Phase2/PPEItems/PPE_HairCap", 0.30f, 0.38f),
        new("Phase1/N95", 0.66f, 0.18f),
    };

    private static Transform Ace => EditorSceneManager.GetActiveScene().GetRootGameObjects()
        .First(g => g.name == "Ace").transform;

    private static Transform FindItem(string path) =>
        Ace.Find(path) ?? throw new InvalidOperationException("找不到 Ace/" + path);

    private static GameObject Box => FindItem("Phase3/placeObjs/Container").gameObject;

    [MenuItem("Tools/Ace/Arrange Floor Supply Box")]
    public static void ApplyToScene()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        Configure(Box);
        EditorSceneManager.MarkSceneDirty(Box.scene);
    }

    /// <summary>箱子放到地上、調整大小，重建碰撞與箱內空間，再把所有物品丟進去。</summary>
    public static void Configure(GameObject box)
    {
        var rigidbody = box.GetComponent<Rigidbody>();
        rigidbody.isKinematic = true;
        rigidbody.useGravity = false;
        var body = FitVisual(box);

        foreach (var collider in box.GetComponents<Collider>()) collider.enabled = false;
        foreach (var name in new[] { "SupplyBoxColliders", "SupplyBoxCollider" })
        {
            var old = box.transform.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
        BuildColliders(WorldUnitChild(box.transform, "SupplyBoxColliders"), body);

        // 箱內空間（穿戴判定不算還在箱子裡的物品），到箱口上方 5 cm
        var volume = box.transform.Find("StorageVolume");
        if (volume == null) volume = WorldUnitChild(box.transform, "StorageVolume");
        float top = Height + 0.05f;
        SetWorldUnit(volume, new Vector3(EastRimX - SizeX * 0.5f, top * 0.5f, CenterZ));
        // 不用 ??：編輯器中找不到元件時 GetComponent 回傳的是「假 null」物件
        var storage = volume.GetComponent<StorageBox>();
        if (storage == null) storage = volume.gameObject.AddComponent<StorageBox>();
        storage.Size = new Vector3(SizeX - 0.03f, top, SizeZ - 0.03f);
        storage.BoxRoot = box.transform;
        EditorUtility.SetDirty(storage);

        Repack();
        InstallCarry();
    }

    /// <summary>
    /// 器材箱可以伸手抓兩端把手搬走（2026-11-30，SupplyBoxCarry）。可重複執行。
    /// - 抓取區：箱子兩端 Latch 零件（視覺上的把手）的位置，從箱壁內 1 cm 到外側 5 cm 的觸發器：
    ///   不擋箱內物品，伸手進箱子拿東西時也不容易誤抓到箱子（北牆內側立著警示牌）。
    /// - 抓取設定沿用 N95 的 HandGrabInteractable（捏、握都可以、不用固定手勢）；Grabbable 移動的是器材箱根物件，
    ///   不用自己的剛體、不丟擲，單手／雙手都交給 SupplyBoxCarry。
    /// - 收警示牌放置區、繩捲掉落回復點掛到箱子底下，跟著箱子走；器材箱加進 TutorialManager.trackedItems，
    ///   重新練習時回到預設起點（使用者決定）。
    /// </summary>
    public static void InstallCarry()
    {
        var box = Box;
        var root = box.transform;
        var old = root.Find("CarryHandles");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var handles = WorldUnitChild(root, "CarryHandles");
        var rigidbody = handles.gameObject.AddComponent<Rigidbody>();
        rigidbody.isKinematic = true;
        rigidbody.useGravity = false;
        var model = root.Find("RuntimeVisual").GetComponentsInChildren<Renderer>(true);
        foreach (var (latchName, outward) in new[] { ("SpillKit_Part_2", -1f), ("SpillKit_Part_3", 1f) })
        {
            var latch = model.First(r => r.name == latchName).bounds;
            float inner = outward < 0f ? latch.max.z + 0.01f : latch.min.z - 0.01f;
            float outer = outward < 0f ? latch.min.z - 0.05f : latch.max.z + 0.05f;
            var zone = new GameObject(outward < 0f ? "HandleSouth" : "HandleNorth");
            zone.transform.SetParent(handles, false);
            zone.transform.position = new Vector3(latch.center.x, (latch.min.y - 0.03f + Height + 0.02f) * 0.5f, (inner + outer) * 0.5f);
            var collider = zone.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(latch.size.x + 0.02f, Height + 0.02f - (latch.min.y - 0.03f), Mathf.Abs(outer - inner));
        }

        var grabbable = handles.gameObject.AddComponent<Oculus.Interaction.Grabbable>();
        var carry = box.GetComponent<SupplyBoxCarry>();
        if (carry == null) carry = box.AddComponent<SupplyBoxCarry>();
        var carrySo = new SerializedObject(carry);
        carrySo.FindProperty("handleGrabbable").objectReferenceValue = grabbable;
        carrySo.FindProperty("body").objectReferenceValue = model.First(r => r.name == "SpillKit_Part_0");
        carrySo.ApplyModifiedProperties();
        var grabSo = new SerializedObject(grabbable);
        grabSo.FindProperty("_oneGrabTransformer").objectReferenceValue = carry;
        grabSo.FindProperty("_twoGrabTransformer").objectReferenceValue = carry;
        grabSo.FindProperty("_targetTransform").objectReferenceValue = root;
        grabSo.FindProperty("_maxGrabPoints").intValue = 2;
        grabSo.FindProperty("_rigidbody").objectReferenceValue = null;
        grabSo.FindProperty("_kinematicWhileSelected").boolValue = false;
        grabSo.FindProperty("_throwWhenUnselected").boolValue = false;
        grabSo.ApplyModifiedProperties();

        var interactable = handles.gameObject.AddComponent<Oculus.Interaction.HandGrab.HandGrabInteractable>();
        EditorUtility.CopySerialized(FindItem("Phase1/N95").GetComponent<Oculus.Interaction.HandGrab.HandGrabInteractable>(), interactable);
        var interactableSo = new SerializedObject(interactable);
        interactableSo.FindProperty("_pointableElement").objectReferenceValue = grabbable;
        interactableSo.FindProperty("_rigidbody").objectReferenceValue = rigidbody;
        interactableSo.FindProperty("_interactorFilters").arraySize = 0;
        interactableSo.FindProperty("_handGrabPoses").arraySize = 0;
        interactableSo.ApplyModifiedProperties();

        // 跟著箱子走的定位點
        foreach (var point in ReturnPoints()) point.SetParent(root, true);

        var manager = Object.FindAnyObjectByType<TutorialManager>(FindObjectsInactive.Include);
        var managerSo = new SerializedObject(manager);
        var tracked = managerSo.FindProperty("trackedItems");
        bool listed = false;
        for (int i = 0; i < tracked.arraySize; i++)
            if (tracked.GetArrayElementAtIndex(i).objectReferenceValue == box) listed = true;
        if (!listed)
        {
            tracked.arraySize++;
            tracked.GetArrayElementAtIndex(tracked.arraySize - 1).objectReferenceValue = box;
            managerSo.ApplyModifiedProperties();
        }
        EditorSceneManager.MarkSceneDirty(box.scene);
        Debug.Log("[SupplyBoxLayout] 器材箱可搬動：兩端把手抓取區、SupplyBoxCarry、重新練習回到預設起點。");
    }

    /// <summary>收警示牌放置區、繩捲掉落回復點（裝好搬運後在箱子底下，之前在 Phase1 底下）。</summary>
    private static IEnumerable<Transform> ReturnPoints()
    {
        var root = Box.transform;
        var phase1 = FindItem("Phase1");
        foreach (var name in new[] { "sign_placeZone", "sign_placeZone2" })
        {
            var t = root.Find(name) ?? phase1.Find(name);
            if (t != null) yield return t;
        }
        var cordon = FindItem("Phase1/Cordon");
        var recovery = root.Find("ReelRecoveryPoint") ?? cordon.Find("ReelRecoveryPoint");
        if (recovery != null) yield return recovery;
    }

    /// <summary>
    /// 把所有物品重新丟進箱子（固定亂數種子）。模型安裝工具換完物品外觀後呼叫。
    /// 場景其他剛體在模擬期間暫時固定，不會被動到。
    /// </summary>
    public static void Repack()
    {
        var box = Box;
        var floor = BottomExtents(BoxBody(box));
        var items = Drops.Select(d => FindItem(d.Path)).ToArray();
        var bodies = items.Select(t => t.GetComponent<Rigidbody>()).ToArray();

        var frozen = Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude)
            .Where(rb => !rb.isKinematic && !bodies.Contains(rb)).ToArray();
        foreach (var rb in frozen) rb.isKinematic = true;
        var previousMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        try
        {
            // 先全部移到遠處固定，再一件件丟
            for (int i = 0; i < items.Length; i++)
            {
                bodies[i].isKinematic = true;
                Move(items[i], bodies[i], new Vector3(20f + i, 10f, 20f), items[i].rotation);
            }
            for (int i = 0; i < items.Length; i++)
                if (Drops[i].Pose == Pose.Upright) FlatBase(items[i], bodies[i]);
            var random = new System.Random(Seed);
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < items.Length; i++)
            {
                SpawnAbove(items[i], bodies[i], Drops[i], floor, items.Take(i), random);
                Simulate(DropInterval, dt);
            }
            for (float t = 0f; t < MaxSettleTime && bodies.Any(b => !b.IsSleeping()); t += dt)
                Physics.Simulate(dt);
            for (int round = 0; round < MaxWakeRounds; round++)
            {
                var before = items.Select(t => t.position).ToArray();
                foreach (var b in bodies) b.WakeUp();
                Simulate(WakeRound, dt);
                float shift = items.Select((t, k) => Vector3.Distance(t.position, before[k])).Max();
                if (shift < SettledShift) break;
                if (round == MaxWakeRounds - 1)
                    Debug.LogWarning($"[SupplyBoxLayout] 喚醒 {MaxWakeRounds} 輪後仍有物品在滑（{shift * 1000f:F1} mm／輪）");
            }
            foreach (var b in bodies)
            {
                b.linearVelocity = Vector3.zero;
                b.angularVelocity = Vector3.zero;
            }
        }
        finally
        {
            Physics.simulationMode = previousMode;
            foreach (var rb in frozen) rb.isKinematic = false;
        }
        Physics.SyncTransforms();
        AlignReturnZones();
        Validate(items, bodies);
        EditorSceneManager.MarkSceneDirty(box.scene);
    }

    /// <summary>
    /// 立著放的瓶子只有膠囊碰撞體，底部是半球、站不住（2026-12-01 重排時水瓶倒下撞歪警示牌，繩捲架在牌子上）：
    /// 底部加一塊薄方塊當平底（實物也是平底），躺著時方塊的角也讓它不會一路滾走。可重複執行。
    /// </summary>
    private static void FlatBase(Transform item, Rigidbody body)
    {
        var capsule = item.GetComponentsInChildren<CapsuleCollider>()
            .FirstOrDefault(c => c.enabled && !c.isTrigger && c.attachedRigidbody == body && c.direction == 1);
        if (capsule == null) return;
        var old = capsule.transform.Find("FlatBase");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var go = new GameObject("FlatBase");
        go.transform.SetParent(capsule.transform, false);
        go.layer = capsule.gameObject.layer;
        float bottom = capsule.center.y - capsule.height * 0.5f;
        // 方塊對角線約等於膠囊直徑：側面不突出瓶身
        float side = capsule.radius * 1.45f, thickness = capsule.radius * 0.5f;
        var box = go.AddComponent<BoxCollider>();
        box.center = new Vector3(capsule.center.x, bottom + thickness * 0.5f, capsule.center.z);
        box.size = new Vector3(side, thickness, side);
        box.sharedMaterial = capsule.sharedMaterial;
    }

    private static void Simulate(float seconds, float dt)
    {
        for (float t = 0f; t < seconds; t += dt) Physics.Simulate(dt);
    }

    /// <summary>在落點（加亂數偏移、轉向、少許傾斜）正下方那堆的頂端上方 DropGap 放手。</summary>
    private static void SpawnAbove(Transform item, Rigidbody body, Drop drop, Rect floor, IEnumerable<Transform> dropped,
        System.Random random)
    {
        float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);
        var rotation = drop.Pose switch
        {
            // 躺著的長邊順著 z
            Pose.Lying => Quaternion.Euler(0f, Range(-YawJitter, YawJitter) + (random.Next(2) == 0 ? 0f : 180f), 0f) *
                          Quaternion.Euler(90f, 0f, 0f),
            // 轉向偏移跟著落點偏移縮小：排得很緊的一排轉一點就會變寬撞到隔壁
            Pose.Upright => Quaternion.Euler(0f, (drop.Yaw ?? Range(0f, 360f)) + Range(-YawJitter, YawJitter) * 0.4f * (drop.Jitter / Jitter), 0f),
            _ => Quaternion.Euler(Range(-Tilt, Tilt), (drop.Yaw ?? Range(0f, 360f)) + Range(-YawJitter, YawJitter), Range(-Tilt, Tilt)),
        };
        var target = new Vector3(Mathf.Lerp(floor.xMin, floor.xMax, drop.Target.x) + Range(-drop.Jitter, drop.Jitter), 5f,
            Mathf.Lerp(floor.yMin, floor.yMax, drop.Target.y) + Range(-drop.Jitter, drop.Jitter));
        Move(item, body, target, rotation);
        // 落點是物件位置（樞紐）；整件超出箱底範圍時推回來，避免卡在斜牆上
        var reach = ColliderBounds(item);
        float dx = Mathf.Max(0f, floor.xMin - reach.min.x) - Mathf.Max(0f, reach.max.x - floor.xMax);
        float dz = Mathf.Max(0f, floor.yMin - reach.min.z) - Mathf.Max(0f, reach.max.z - floor.yMax);
        Move(item, body, item.position + new Vector3(dx, 0f, dz), rotation);
        var bounds = ColliderBounds(item);
        float stackTop = 0f;
        foreach (var other in dropped)
        {
            var b = ColliderBounds(other);
            if (b.min.x < bounds.max.x && bounds.min.x < b.max.x && b.min.z < bounds.max.z && bounds.min.z < b.max.z)
                stackTop = Mathf.Max(stackTop, b.max.y);
        }
        Move(item, body, item.position + Vector3.up * (stackTop + DropGap - bounds.min.y), rotation);

        body.isKinematic = false;
        body.useGravity = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }

    private static void Move(Transform item, Rigidbody body, Vector3 position, Quaternion rotation)
    {
        item.SetPositionAndRotation(position, rotation);
        body.position = position;
        body.rotation = rotation;
        Physics.SyncTransforms();
    }

    /// <summary>
    /// Phase6 收警示牌：放回箱子裡就算（PlacementZone.storageArea），沒有固定格位；放置區移到箱口中央，
    /// 拿著警示牌時引導標記標在箱子上方。每個放置區只收自己那一面（兩區都收任一面時，同一面會被算兩次）。
    /// 繩捲原位與撤除時掉落的回復點＝箱內堆放位置；CordonSystem 在 Awake 讀繩捲位置當原位。
    /// </summary>
    private static void AlignReturnZones()
    {
        var storage = Box.GetComponentInChildren<StorageBox>(true);
        var signs = new[] { FindItem("Phase1/banner sign toxic"), FindItem("Phase1/banner sign toxic (1)") };
        var points = ReturnPoints().ToArray();
        var zones = new[] { points.FirstOrDefault(t => t.name == "sign_placeZone"), points.FirstOrDefault(t => t.name == "sign_placeZone2") };
        for (int i = 0; i < signs.Length; i++)
        {
            if (zones[i] == null) continue;
            zones[i].SetPositionAndRotation(new Vector3(EastRimX - SizeX * 0.5f + (i - 0.5f) * 0.2f, Height, CenterZ), Quaternion.identity);
            var so = new SerializedObject(zones[i].GetComponent<PlacementZone>());
            so.FindProperty("storageArea").objectReferenceValue = storage;
            var expected = so.FindProperty("expectedItem");
            expected.arraySize = 1;
            expected.GetArrayElementAtIndex(0).objectReferenceValue = signs[i].gameObject;
            so.ApplyModifiedProperties();
        }
        var reel = FindItem("Phase1/Cordon/reel");
        var placeZone = reel.parent.Find("reel_placeZone");
        if (placeZone != null) placeZone.SetPositionAndRotation(reel.position, reel.rotation);
        var recovery = points.FirstOrDefault(t => t.name == "ReelRecoveryPoint");
        if (recovery != null) recovery.SetPositionAndRotation(reel.position, reel.rotation);
    }

    /// <summary>蓋子轉到北側（西、南、東三面留給學員伸手），外殼縮放到 SizeX × Height × SizeZ（箱口最寬處）、底部貼地。</summary>
    private static Renderer FitVisual(GameObject box)
    {
        var visual = box.transform.Find("RuntimeVisual");
        var model = visual.GetComponentsInChildren<Renderer>(true);
        var body = model.First(r => r.name == "SpillKit_Part_0");
        var lid = model.First(r => r.name == "SpillKit_Part_4");

        // 蓋子目前在箱身的哪一側，轉到 +Z（北）。重跑時已在北側，不再轉
        Vector3 toLid = Vector3.ProjectOnPlane(lid.bounds.center - body.bounds.center, Vector3.up);
        float turn = Mathf.Round(Vector3.SignedAngle(toLid, Vector3.forward, Vector3.up) / 90f) * 90f;
        float yaw = Mathf.Round(visual.rotation.eulerAngles.y / 90f) * 90f + turn;
        visual.rotation = Quaternion.Euler(0f, yaw, 0f);

        var size = body.bounds.size;
        var target = new Vector3(SizeX, Height, SizeZ);
        var scale = visual.localScale;
        var axes = new[] { visual.right, visual.up, visual.forward };
        for (int i = 0; i < 3; i++)
        {
            var a = axes[i];
            int w = Mathf.Abs(a.x) > 0.7f ? 0 : Mathf.Abs(a.y) > 0.7f ? 1 : 2;
            scale[i] *= target[w] / size[w];
        }
        visual.localScale = scale;
        var b = body.bounds;
        visual.position += new Vector3(EastRimX - b.max.x, -b.min.y, CenterZ - b.center.z);
        return body;
    }

    private static Renderer BoxBody(GameObject box) =>
        box.transform.Find("RuntimeVisual").GetComponentsInChildren<Renderer>(true).First(r => r.name == "SpillKit_Part_0");

    /// <summary>箱身網格的世界座標頂點（模型匯入時關閉讀寫，編輯器中仍可讀）。</summary>
    private static Vector3[] WorldVertices(Renderer body)
    {
        var matrix = body.transform.localToWorldMatrix;
        return body.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => matrix.MultiplyPoint3x4(v)).ToArray();
    }

    /// <summary>某高度範圍內頂點的外緣（x、z 範圍）。</summary>
    private static Rect Slice(Vector3[] vertices, float minY, float maxY)
    {
        var s = vertices.Where(v => v.y >= minY && v.y <= maxY).ToArray();
        return Rect.MinMaxRect(s.Min(v => v.x), s.Min(v => v.z), s.Max(v => v.x), s.Max(v => v.z));
    }

    /// <summary>
    /// 底板＋四面斜牆。箱壁是直的斜面：量箱底上方（y 1～3 cm）與箱口下方的外緣，連成每一面牆的外表面，
    /// 往內 WallThickness 是內表面；碰撞方塊的內面貼著內表面、往外加厚（厚一點不容易被快速移動的物品穿過）。
    /// </summary>
    private static void BuildColliders(Transform root, Renderer body)
    {
        var vertices = WorldVertices(body);
        float y0 = 0.02f, y1 = Height - 0.02f;
        var low = Slice(vertices, 0.01f, 0.03f);
        var high = Slice(vertices, Height - 0.03f, Height - 0.01f);
        float top = Height + 0.02f;

        float t = ColliderThickness;
        AddBox(root, "Floor", new Vector3(low.center.x, InnerFloorY - t * 0.5f, low.center.y),
            Quaternion.identity, new Vector3(high.width, t, high.height));
        // 每面牆：外緣在 y0 的位置 a0、在 y1 的位置 a1；sign＝往外的方向（西、南為 −1）
        void Wall(string name, bool alongX, float a0, float a1, float sign)
        {
            float inner0 = a0 - sign * WallThickness, inner1 = a1 - sign * WallThickness;
            float slope = (inner1 - inner0) / (y1 - y0);                 // 每升高 1 m 往外多少
            float angle = Mathf.Atan(slope) * Mathf.Rad2Deg;
            float midY = (0f + top) * 0.5f;
            float innerMid = inner0 + slope * (midY - y0);
            float length = top / Mathf.Cos(angle * Mathf.Deg2Rad);
            // 牆面往外的法線（水平, 垂直）：牆的方向是 (slope, 1)，垂直於它、水平分量朝外的是 sign × (1, −slope)
            var normal2 = new Vector2(sign, -sign * slope).normalized;
            float offset = t * 0.5f;
            Vector3 center, size;
            Quaternion rotation;
            if (alongX)
            {
                center = new Vector3(innerMid + normal2.x * offset, midY + normal2.y * offset, high.center.y);
                rotation = Quaternion.Euler(0f, 0f, -angle);
                size = new Vector3(t, length, high.height + 2f * t);
            }
            else
            {
                center = new Vector3(high.center.x, midY + normal2.y * offset, innerMid + normal2.x * offset);
                rotation = Quaternion.Euler(angle, 0f, 0f);
                size = new Vector3(high.width + 2f * t, length, t);
            }
            AddBox(root, name, center, rotation, size);
        }
        Wall("West", true, low.xMin, high.xMin, -1f);
        Wall("East", true, low.xMax, high.xMax, 1f);
        Wall("South", false, low.yMin, high.yMin, -1f);
        Wall("North", false, low.yMax, high.yMax, 1f);
    }

    private static void AddBox(Transform parent, string name, Vector3 position, Quaternion rotation, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, rotation);
        go.AddComponent<BoxCollider>().size = size;
    }

    /// <summary>箱底外緣範圍（x、z），丟物品的水平範圍。</summary>
    private static Rect BottomExtents(Renderer body) => Slice(WorldVertices(body), 0.01f, 0.03f);

    private static Transform WorldUnitChild(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        SetWorldUnit(t, Vector3.zero);
        return t;
    }

    /// <summary>世界旋轉 0、縮放 1（器材箱根物件有旋轉與 0.07 縮放）。</summary>
    private static void SetWorldUnit(Transform t, Vector3 position)
    {
        t.SetPositionAndRotation(position, Quaternion.identity);
        var s = t.parent.lossyScale;
        t.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
    }

    private static Bounds ColliderBounds(Transform item)
    {
        var rigidbody = item.GetComponent<Rigidbody>();
        var colliders = item.GetComponentsInChildren<Collider>()
            .Where(c => c.enabled && !c.isTrigger && c.attachedRigidbody == rigidbody).ToArray();
        if (colliders.Length == 0) throw new InvalidOperationException(item.name + " 沒有實體碰撞體");
        var b = colliders[0].bounds;
        foreach (var c in colliders.Skip(1)) b.Encapsulate(c.bounds);
        return b;
    }

    /// <summary>每件都停穩、中心在箱內；回報堆疊最高點。</summary>
    private static void Validate(Transform[] items, Rigidbody[] bodies)
    {
        var problems = new StringBuilder();
        var storage = Box.GetComponentInChildren<StorageBox>(true);
        float pileTop = 0f;
        for (int i = 0; i < items.Length; i++)
        {
            var b = ColliderBounds(items[i]);
            pileTop = Mathf.Max(pileTop, b.max.y);
            if (!storage.Contains(b.center))
                problems.AppendLine($"{items[i].name} 不在箱內：中心 {b.center:F3}");
            if (!bodies[i].IsSleeping() && bodies[i].linearVelocity.magnitude > 0.01f)
                problems.AppendLine($"{items[i].name} 沒停穩（{bodies[i].linearVelocity.magnitude:F3} m/s）");
        }
        CheckNothingBuried(items, problems);
        if (problems.Length > 0) throw new InvalidOperationException("[SupplyBoxLayout] 箱內物品有問題：\n" + problems);
        Debug.Log($"[SupplyBoxLayout] {items.Length} 件物品已丟進器材箱並停穩、沒有被晚用到的物品壓住，堆疊最高 {pileTop * 100f:F1} cm（箱口 {Height * 100f:F0} cm）。");
    }

    /// <summary>
    /// 先用到的不能被晚用到的壓住（非本步驟的物品拿不起來，壓在上面就拿不到底下要用的）。
    /// 在每件的範圍內由上往下打 5×5 條射線，打到這件之前先打到的物品若比它晚用到，就算被那件蓋住；
    /// 蓋住超過 MaxBuried 比例就報錯。
    /// </summary>
    private static void CheckNothingBuried(Transform[] items, StringBuilder problems)
    {
        var order = UseOrder(items, problems);
        var owner = items.ToDictionary(t => t.GetComponent<Rigidbody>(), t => t);
        const int n = 5;
        foreach (var item in items)
        {
            var self = item.GetComponent<Rigidbody>();
            var b = ColliderBounds(item);
            int samples = 0;
            var coveredBy = new Dictionary<Transform, int>();
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                var from = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (i + 0.5f) / n), Height + 0.5f,
                    Mathf.Lerp(b.min.z, b.max.z, (j + 0.5f) / n));
                var hits = Physics.RaycastAll(from, Vector3.down, Height + 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .OrderBy(h => h.distance).ToArray();
                int k = Array.FindIndex(hits, h => h.collider.attachedRigidbody == self);
                if (k < 0) continue;
                samples++;
                for (int a = 0; a < k; a++)
                {
                    var body = hits[a].collider.attachedRigidbody;
                    if (body == null || !owner.TryGetValue(body, out var above)) continue;
                    if (order[above] > order[item]) coveredBy[above] = coveredBy.TryGetValue(above, out int c) ? c + 1 : 1;
                    break;
                }
            }
            foreach (var pair in coveredBy)
                if (pair.Value > MaxBuried * samples)
                    problems.AppendLine($"{item.name} 被比它晚用到的 {pair.Key.name} 壓住 {pair.Value * 100 / samples}%");
        }
    }

    /// <summary>每件物品第一次被步驟用到的先後（依教案步驟順序，同一步依 Handler 回報順序，例如 PPE 穿戴順序）。</summary>
    private static Dictionary<Transform, int> UseOrder(Transform[] items, StringBuilder problems)
    {
        var order = new Dictionary<Transform, int>();
        var manager = Object.FindAnyObjectByType<TutorialManager>(FindObjectsInactive.Include);
        var phases = new SerializedObject(manager).FindProperty("phases");
        int rank = 0;
        for (int p = 0; p < phases.arraySize; p++)
        {
            var phase = phases.GetArrayElementAtIndex(p).objectReferenceValue as TutorialPhase;
            if (phase == null) continue;
            var steps = new SerializedObject(phase).FindProperty("steps");
            for (int s = 0; s < steps.arraySize; s++)
            {
                var step = steps.GetArrayElementAtIndex(s).objectReferenceValue as StepController;
                var handler = step == null ? null : step.GetComponent<IStepHandler>();
                if (handler == null) continue;
                foreach (var used in handler.GetTrackedObjects())
                {
                    rank++;
                    if (used == null) continue;
                    foreach (var item in items)
                        if (!order.ContainsKey(item) && used.transform.IsChildOf(item)) order[item] = rank;
                }
            }
        }
        foreach (var item in items)
            if (!order.ContainsKey(item))
            {
                problems.AppendLine($"{item.name} 沒有任何步驟用到，無法判斷該放上層或下層");
                order[item] = int.MaxValue;
            }
        return order;
    }
}
