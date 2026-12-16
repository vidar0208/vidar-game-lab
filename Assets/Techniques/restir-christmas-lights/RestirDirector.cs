// Scene director. 1,000 bulbs on a cone tree in an analytic room, direct light only, rendered three ways by
// Restir.compute into one 1080 x 1920 HDR texture (three 1080 x 640 rows, same camera, same frame, same bulbs):
//   row 1 KUniform (1 random bulb, 1 shadow ray), row 2 KRis (32 candidates, 1 shadow ray),
//   row 3 KTemporal + KSpatial (ReSTIR: RIS + last frame + 5 neighbours; 2 shadow rays: visibility reuse + shading).
// Every frame KRef shades all 1,000 bulbs with their own shadow rays; KErr returns the relative RMSE of each row's
// luminance against it (surface pixels only). The bulbs run a chase: power changes every frame, positions do not.
// -p206time: GPU cost per method -> /tmp/p206_time.json. Error series -> /tmp/p206_series.json at the end.
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace GameTech.Posts.P206
{
    public class RestirDirector : MonoBehaviour
    {
        public const int NL = 1000, W = 1080, H = 640, Cand = 32;
        public ComputeShader cs; public Material show; public LabelSpec[] heads, subs, lives; public LabelSpec note, refLabel;
        public int spatialN = 0; public float exposure = 1.35f, bulbGain = 60f, power = 0.012f, amb = 0.015f;
        public Vector3 camPos = new Vector3(0, 1.2f, -1.7f), camLook = new Vector3(-0.5f, 1.3f, 1.2f); public float tanHalf = 0.54f;
        ComputeBuffer lightBuf, cur, prev, sout, errBuf; RenderTexture g0, g1, g2, g3, outRT, refRT;
        Vector4[] ldata; Color[] lcol; float[] ls; Vector4[] errData;
        int kG, kU, kR, kT, kS, kRef, kErr, frame; bool gbufDone, timing, done;
        List<float>[] series = { new List<float>(), new List<float>(), new List<float>() }, biasSer = { new List<float>(), new List<float>(), new List<float>() };
        float[] bias = new float[3];
        static float _t0 = -1;
        static float T0 { get { if (_t0 < 0) { _t0 = 0; float.TryParse(FrameCapturer.Arg("-t0", "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out _t0); } return _t0; } }

        static readonly Color[] Palette = { new Color(1f, 0.78f, 0.45f), new Color(1f, 0.12f, 0.08f), new Color(0.15f, 1f, 0.25f), new Color(0.2f, 0.35f, 1f), new Color(1f, 0.6f, 0.1f) };
        static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        RenderTexture RT(int w, int h)
        {
            var r = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBFloat) { enableRandomWrite = true, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            r.Create(); return r;
        }

        void Awake()
        {
            timing = FrameCapturer.Flag("-p206time"); if (FrameCapturer.Flag("-p206spatial")) spatialN = 5;
            kG = cs.FindKernel("KGBuf"); kU = cs.FindKernel("KUniform"); kR = cs.FindKernel("KRis"); kT = cs.FindKernel("KTemporal");
            kS = cs.FindKernel("KSpatial"); kRef = cs.FindKernel("KRef"); kErr = cs.FindKernel("KErr");
            g0 = RT(W, H); g1 = RT(W, H); g2 = RT(W, H); g3 = RT(W, H); refRT = RT(W, H); outRT = RT(W, 3 * H);
            lightBuf = new ComputeBuffer(NL, 32); cur = new ComputeBuffer(W * H, 16); prev = new ComputeBuffer(W * H, 16); sout = new ComputeBuffer(W * H, 16);
            int groups = ((W + 7) / 8) * ((H + 7) / 8); errBuf = new ComputeBuffer(2 * groups, 16); errData = new Vector4[2 * groups];

            // bulbs: equal-area spiral (14 turns) on the cone surface, 3 cm out from it, 5 colours of equal luminance
            var rnd = new System.Random(206); ldata = new Vector4[2 * NL]; lcol = new Color[NL]; ls = new float[NL];
            Vector3 apex = new Vector3(0, 2.35f, 1.2f); float baseY = 0.36f, R = 0.82f, Ht = apex.y - baseY;
            for (int i = 0; i < NL; i++)
            {
                float s = (i + 0.5f) / NL, r = R * Mathf.Sqrt(1 - s), h = Ht * (1 - r / R);
                float th = 2 * Mathf.PI * 14f * (1 - r / R) + (float)(rnd.NextDouble() - 0.5) * 0.15f;
                ldata[2 * i] = new Vector4(apex.x + (r + 0.03f) * Mathf.Cos(th), baseY + h, apex.z + (r + 0.03f) * Mathf.Sin(th), 0.012f);
                var c = Palette[rnd.Next(Palette.Length)]; lcol[i] = c / Lum(c); ls[i] = s;
            }
            cs.SetInt("_SpatialN", spatialN); cs.SetInt("_W", W); cs.SetInt("_H", H); cs.SetInt("_NL", NL); cs.SetInt("_Cand", Cand);
            cs.SetFloat("_Amb", amb); cs.SetFloat("_BulbGain", bulbGain);
            var f = (camLook - camPos).normalized; var right = Vector3.Cross(Vector3.up, f).normalized; var up = Vector3.Cross(f, right);
            cs.SetVector("_CamPos", camPos); cs.SetVector("_CamF", f); cs.SetVector("_CamR", right); cs.SetVector("_CamU", up);
            cs.SetFloat("_TanHalf", tanHalf); cs.SetFloat("_Aspect", (float)W / H);
            show.SetTexture("_MainTex", outRT); show.SetTexture("_RefTex", refRT); show.SetFloat("_Exposure", exposure);
        }

        void Bind(int k)
        {
            cs.SetBuffer(k, "_Lights", lightBuf);
            cs.SetTexture(k, "_G0", g0); cs.SetTexture(k, "_G1", g1); cs.SetTexture(k, "_G2", g2); cs.SetTexture(k, "_G3", g3);
            cs.SetTexture(k, "_Out", outRT); cs.SetTexture(k, "_RefOut", refRT);
            cs.SetBuffer(k, "_Cur", cur); cs.SetBuffer(k, "_Prev", prev); cs.SetBuffer(k, "_SOut", sout); cs.SetBuffer(k, "_Err", errBuf);
        }
        void Run(int k, int outY0) { Bind(k); cs.SetInt("_OutY0", outY0); cs.Dispatch(k, (W + 7) / 8, (H + 7) / 8, 1); }

        // chase: a brightness wave runs up the spiral, 0.35 .. 1 of full power
        void SetLights(float t)
        {
            for (int i = 0; i < NL; i++)
            {
                float w = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * (t * 0.5f - ls[i] * 6f)), 4f);
                var c = lcol[i] * (power * (0.35f + 0.65f * w));
                ldata[2 * i + 1] = new Vector4(c.r, c.g, c.b, 0);
            }
            lightBuf.SetData(ldata);
        }

        // ReSTIR row: temporal (needs last frame's spatial output) then spatial; spatial output becomes "previous"
        void Restir()
        {
            cs.SetInt("_UseTemporal", frame > 0 ? 1 : 0);
            Run(kT, 0); Run(kS, 0);
            var tmp = prev; prev = sout; sout = tmp;
        }
        void Step(float t)
        {
            SetLights(t);
            if (!gbufDone) { Run(kG, 0); gbufDone = true; }
            cs.SetInt("_Frame", frame);
            Run(kU, 2 * H); Run(kR, H); Restir();
            frame++;
        }
        float[] Errors()
        {
            Run(kRef, 0); Run(kErr, 0); errBuf.GetData(errData);
            double a = 0, b = 0, c = 0, r = 0, n = 0, ba = 0, bb = 0, bc = 0;
            for (int g = 0; g < errData.Length / 2; g++)
            {
                var e = errData[2 * g]; a += e.x; b += e.y; c += e.z; r += e.w;
                var k = errData[2 * g + 1]; n += k.x; ba += k.y; bb += k.z; bc += k.w;
            }
            double mean = r / n;
            bias[0] = (float)(ba / r); bias[1] = (float)(bb / r); bias[2] = (float)(bc / r);
            return new[] { (float)(System.Math.Sqrt(a / n) / mean), (float)(System.Math.Sqrt(b / n) / mean), (float)(System.Math.Sqrt(c / n) / mean) };
        }

        void Update()
        {
            if (timing) { if (FrameCapturer.T > 0 && !done) Timing(); return; }
            float t = FrameCapturer.T + T0;
            Step(t);
            var e = Errors();
            for (int r = 0; r < 3; r++) { series[r].Add(e[r]); biasSer[r].Add(bias[r]); }
            string[] hd = { "1 RANDOM BULB", "RIS: BEST OF 32", "ReSTIR: + LAST FRAME" };
            string[] sb = { "1 of 1,000 bulbs at random, 1 shadow ray", "weigh 32 bulbs, keep 1, 1 shadow ray", "keeps its pick across frames, 2 shadow rays" };
            for (int r = 0; r < 3; r++)
            {
                heads[r].text = hd[r]; subs[r].text = sb[r];
                lives[r].text = $"error {100 * e[r]:F0}%";
                lives[r].color = e[r] > 0.5f ? new Color(1f, 0.5f, 0.4f) : e[r] > 0.25f ? new Color(1f, 0.82f, 0.4f) : new Color(0.6f, 1f, 0.65f);
            }
            if (refLabel != null) refLabel.text = "all 1,000 bulbs (reference)";
            note.text = t < 4f ? "1,000 bulbs, exact shadows, same frame" : "";
        }
        void OnDestroy()
        {
            lightBuf?.Release(); cur?.Release(); prev?.Release(); sout?.Release(); errBuf?.Release();
            if (timing || series[0].Count == 0) return;
            var sb = new StringBuilder("{\"fps\":30,\"rows\":[");
            for (int r = 0; r < 3; r++) { sb.Append(r > 0 ? ",[" : "["); for (int i = 0; i < series[r].Count; i++) sb.Append((i > 0 ? "," : "") + series[r][i].ToString("F4", CultureInfo.InvariantCulture)); sb.Append("]"); }
            sb.Append("],\"bias\":[");
            for (int r = 0; r < 3; r++) { sb.Append(r > 0 ? ",[" : "["); for (int i = 0; i < biasSer[r].Count; i++) sb.Append((i > 0 ? "," : "") + biasSer[r][i].ToString("F4", CultureInfo.InvariantCulture)); sb.Append("]"); }
            sb.Append("]}");
            try { System.IO.File.WriteAllText("/tmp/p206_series.json", sb.ToString()); } catch { }
        }

        double Time(System.Action a, Texture2D px)
        {
            for (int w = 0; w < 3; w++) a();
            Sync(px);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) a();
            Sync(px);
            return sw.Elapsed.TotalMilliseconds / 20.0;
        }
        void Sync(Texture2D px) { var p = RenderTexture.active; RenderTexture.active = outRT; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false); RenderTexture.active = p; }
        void Timing()
        {
            done = true; SetLights(5f); Run(kG, 0); gbufDone = true;
            var px = new Texture2D(1, 1, TextureFormat.RGBAFloat, false);
            double[] u = new double[2], ris = new double[2], re = new double[2];
            for (int pass = 0; pass < 2; pass++)
            {
                re[pass] = Time(() => { cs.SetInt("_Frame", frame++); Restir(); }, px);
                ris[pass] = Time(() => { cs.SetInt("_Frame", frame++); Run(kR, H); }, px);
                u[pass] = Time(() => { cs.SetInt("_Frame", frame++); Run(kU, 2 * H); }, px);
            }
            double rf = Time(() => Run(kRef, 0), px);
            var s = string.Format(CultureInfo.InvariantCulture, "{{\"uniform\":{0:F3},\"ris\":{1:F3},\"restir\":{2:F3},\"ref\":{3:F3},\"w\":{4},\"h\":{5}",
                (u[0] + u[1]) / 2, (ris[0] + ris[1]) / 2, (re[0] + re[1]) / 2, rf, W, H) + "}";
            System.IO.File.WriteAllText("/tmp/p206_time.json", s);
            Debug.Log("[p206t] " + s + string.Format(CultureInfo.InvariantCulture, " passes u {0:F3}/{1:F3} ris {2:F3}/{3:F3} restir {4:F3}/{5:F3}", u[0], u[1], ris[0], ris[1], re[0], re[1]));
        }
    }
}
