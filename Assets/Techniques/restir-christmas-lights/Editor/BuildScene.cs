// Builds the scene: one orthographic camera looking at a full-screen quad that shows Restir.compute's output
// (three rows, drawn by GameTech/P206 Show), labels, and the director. The room and the tree are ray traced in the
// compute shader, so the scene itself has no meshes or lights.
using GameTech.Posts.P206;
using UnityEditor;
using UnityEngine;

namespace GameTech.Posts
{
    public static class RestirLightsScene
    {
        const string Dir = "Assets/Techniques/restir-christmas-lights/";

        public static void Build()
        {
            var cam = SceneKit.Cam("Cam", new Rect(0, 0, 1, 1), 30f, Color.black, 0, false);
            cam.orthographic = true; cam.orthographicSize = 0.96f; cam.nearClipPlane = 0.01f; cam.farClipPlane = 10f; cam.allowHDR = false;
            cam.transform.position = new Vector3(0, 0, -1); cam.gameObject.tag = "MainCamera";
            var data = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None; data.renderShadows = false;
            var m = new Material(Shader.Find("GameTech/P206 Show")) { name = "Show" }; AssetDatabase.CreateAsset(m, Dir + "Show.mat");
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(q.GetComponent<Collider>()); q.name = "Screen";
            q.transform.localScale = new Vector3(1.08f, 1.92f, 1); q.GetComponent<MeshRenderer>().sharedMaterial = m;
            RenderSettings.ambientLight = Color.black;

            var dr = new GameObject("Director").AddComponent<RestirDirector>();
            dr.cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(Dir + "Restir.compute"); dr.show = m;
            if (dr.cs == null) Debug.LogError("[gt] P206: Restir.compute not found");
            dr.heads = new[] { LabelSpec.Create("", 0.03f, 0.963f, 32), LabelSpec.Create("", 0.03f, 0.630f, 32), LabelSpec.Create("", 0.03f, 0.297f, 32) };
            dr.subs = new[] { LabelSpec.Create("", 0.03f, 0.938f, 21), LabelSpec.Create("", 0.03f, 0.605f, 21), LabelSpec.Create("", 0.03f, 0.272f, 21) };
            dr.lives = new[] { LabelSpec.Create("", 0.97f, 0.963f, 32, true), LabelSpec.Create("", 0.97f, 0.630f, 32, true), LabelSpec.Create("", 0.97f, 0.297f, 32, true) };
            dr.note = LabelSpec.Create("", 0.03f, 0.905f, 22);
            dr.refLabel = LabelSpec.Create("", 0.985f, 0.121f, 18, true);
            AssetDatabase.SaveAssets();
            Debug.Log("[gt] P206 scene built");
        }
    }
}
