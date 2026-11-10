using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>只調整箱子外觀／碰撞與內容物位置，不縮放教具或修改場景 UI 朝向。</summary>
public static class SupplyBoxLayout
{
    [MenuItem("Tools/Ace/Fit Supply Box To Seven Items")]
    public static void ApplyToScene()
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("Exit Play Mode first.");
        var box = Resources.FindObjectsOfTypeAll<GameObject>().First(g => g.scene.IsValid() && g.name == "Container");
        Configure(box);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(box.scene);
    }

    public static void Configure(GameObject box)
    {
        box.GetComponent<Rigidbody>().isKinematic = true;
        box.GetComponent<Rigidbody>().useGravity = false;
        var table = Resources.FindObjectsOfTypeAll<GameObject>()
            .First(g => g.scene.IsValid() && g.name == "DeskSurface").GetComponent<Collider>();
        float bottom = table.bounds.max.y + 0.002f;
        float floor = bottom + 0.012f;
        var center = new Vector3(-1f, bottom + 0.12f, 0.55f);
        var visual = box.transform.Find("RuntimeVisual");
        var body = visual.GetComponentsInChildren<Renderer>(true).First(r => r.name == "SpillKit_Part_0");

        // 蓋子朝桌面前端開啟，讓學員側的取用空間保持開放。
        visual.rotation = Quaternion.Euler(0f, -90f, 0f);
        var size = body.bounds.size;
        var worldFactor = new Vector3(0.56f / size.x, 0.24f / size.y, 0.44f / size.z);
        visual.localScale = Vector3.Scale(visual.localScale,
            new Vector3(worldFactor.z, worldFactor.y, worldFactor.x));
        visual.position += center - body.bounds.center;

        foreach (var collider in box.GetComponents<Collider>()) collider.enabled = false;
        var old = box.transform.Find("SupplyBoxColliders");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var collisionRoot = new GameObject("SupplyBoxColliders").transform;
        collisionRoot.SetParent(box.transform, false);
        collisionRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var scale = box.transform.lossyScale;
        collisionRoot.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);

        // 加厚底部並啟用教具的連續碰撞，薄墊與瓶子放手時也能穩定落在箱內。
        AddWall(collisionRoot, "Floor", new Vector3(center.x, floor - 0.02f, center.z), new Vector3(0.56f, 0.04f, 0.44f));
        AddWall(collisionRoot, "Left", center + Vector3.left * 0.274f, new Vector3(0.012f, 0.24f, 0.44f));
        AddWall(collisionRoot, "Right", center + Vector3.right * 0.274f, new Vector3(0.012f, 0.24f, 0.44f));
        AddWall(collisionRoot, "Front", center + Vector3.back * 0.214f, new Vector3(0.56f, 0.24f, 0.012f));
        AddWall(collisionRoot, "Back", center + Vector3.forward * 0.214f, new Vector3(0.56f, 0.24f, 0.012f));

        foreach (var name in Slots.Keys) Place(box.transform.Find(name), Slots[name], floor);
        Physics.SyncTransforms();
    }

    private static readonly Dictionary<string, Vector2> Slots = new()
    {
        ["pad"] = new(-1.175f, 0.44f),
        ["cloth"] = new(-0.985f, 0.44f),
        ["cloth2"] = new(-1.175f, 0.64f),
        ["bag"] = new(-0.985f, 0.64f),
        ["fiji water bottle"] = new(-0.805f, 0.405f),
        ["fiji water bottle 2"] = new(-0.805f, 0.55f),
        ["bleach"] = new(-0.805f, 0.695f)
    };

    /// <summary>只把單一物資放回箱內格位，不重建箱子外觀與碰撞。</summary>
    public static void PlaceItem(GameObject box, string name)
    {
        var table = Resources.FindObjectsOfTypeAll<GameObject>()
            .First(g => g.scene.IsValid() && g.name == "DeskSurface").GetComponent<Collider>();
        Place(box.transform.Find(name), Slots[name], table.bounds.max.y + 0.014f);
        Physics.SyncTransforms();
    }

    private static void Place(Transform item, Vector2 slot, float floor)
    {
        var bounds = item.GetComponent<Collider>().bounds;
        item.position += new Vector3(slot.x - bounds.center.x, floor + 0.002f - bounds.min.y,
            slot.y - bounds.center.z);
        var rigidbody = item.GetComponent<Rigidbody>();
        rigidbody.position = item.position;
        rigidbody.rotation = item.rotation;
        rigidbody.useGravity = true;
        rigidbody.isKinematic = false;
        rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }

    private static void AddWall(Transform parent, string name, Vector3 position, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.AddComponent<BoxCollider>().size = size;
    }
}
