using UnityEngine;

/// Simulación shallow-water 2.5D en CPU + malla dinámica (sin shaders).
/// - Actualiza alturas (h) con una ecuación de ondas discreta.
/// - Genera mesh plano y lo deforma cada frame.
/// - Expone muestreo de altura y flujo para boyancia y arrastre.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class AguaFisicas : MonoBehaviour
{
    [Header("Malla/Área")]
    public Vector2 size = new Vector2(40, 40);     // metros XZ
    [Range(8, 256)] public int resolution = 128;   // vértices por lado (costo ~ res^2)
    [Tooltip("Altura inicial del agua (Y en mundo).")]
    public float waterLevel = 0f;

    [Header("Simulación")]
    [Tooltip("Velocidad de onda (m/s).")]
    public float waveSpeed = 6f;
    [Tooltip("Amortiguación (0 = sin pérdida).")]
    [Range(0f, 1f)] public float damping = 0.01f;
    [Tooltip("Escala de altura visible del agua.")]
    public float heightScale = 1f;
    [Tooltip("Pasos de sim por frame (substeps para estabilidad).")]
    [Range(1, 8)] public int simSubsteps = 2;

    [Header("Interacción")]
    [Tooltip("Magnitud del impacto al salpicar (AddDrop).")]
    public float splashStrength = 0.5f;
    [Tooltip("Radio del impacto en celdas.")]
    public int splashRadiusCells = 2;

    Mesh mesh;
    Vector3[] baseVerts, workVerts;
    Vector3[] workNormals;

    // Campos de sim
    float[] h, hPrev;      // alturas
    float dx;              // tamaño de celda
    int N;                 // resolución (lado)
    float invDx2;

    // Para flujo (aprox. derivadas para empuje horizontal)
    Vector2 SampleGradient(int x, int y)
    {
        int xl = Mathf.Max(x - 1, 0);
        int xr = Mathf.Min(x + 1, N - 1);
        int yd = Mathf.Max(y - 1, 0);
        int yu = Mathf.Min(y + 1, N - 1);
        float dhdx = (h[xy(xr, y)] - h[xy(xl, y)]) * 0.5f / dx;
        float dhdz = (h[xy(x, yu)] - h[xy(x, yd)]) * 0.5f / dx;
        // Flujo va "cuesta abajo" (gradiente negativo)
        return new Vector2(-dhdx, -dhdz);
    }

    int xy(int x, int y) => y * N + x;

    void OnEnable()
    {
        BuildMesh();
        InitSim();
        UpdateMesh(0f);
    }

    void OnValidate()
    {
        resolution = Mathf.Clamp(resolution, 8, 256);
        size.x = Mathf.Max(1f, size.x);
        size.y = Mathf.Max(1f, size.y);
        BuildMesh();
        InitSim();
        UpdateMesh(0f);
    }

    void Update()
    {
        float dt = Application.isPlaying ? Time.deltaTime : 0f;
        Simulate(Mathf.Max(0.001f, dt));
        UpdateMesh(waterLevel);
    }

    // --------- API pública ---------

    /// Altura del agua en posición de mundo (Y absoluta).
    public float SampleHeight(Vector3 worldPos)
    {
        Vector2 localXZ = WorldToLocalXZ(worldPos);
        GridBilinear(localXZ, out float hVal, out _);
        return waterLevel + hVal * heightScale;
    }

    /// Flujo superficial (dirección y magnitud) en mundo.
    public Vector3 SampleFlow(Vector3 worldPos)
    {
        Vector2 localXZ = WorldToLocalXZ(worldPos);
        GridBilinear(localXZ, out _, out Vector2 grad);
        // grad es en espacio local XZ → convertir a mundo
        Vector3 localFlow = new Vector3(grad.x, 0f, grad.y);
        return transform.TransformVector(localFlow);
    }

    /// Agrega un "splash" en mundo (impacto).
    public void AddDrop(Vector3 worldPos, float strength = -1f, int radiusCells = -1)
    {
        if (strength < 0f) strength = splashStrength;
        if (radiusCells < 0) radiusCells = splashRadiusCells;

        Vector2 localXZ = WorldToLocalXZ(worldPos);
        int gx = Mathf.RoundToInt((localXZ.x / size.x + 0.5f) * (N - 1));
        int gy = Mathf.RoundToInt((localXZ.y / size.y + 0.5f) * (N - 1));
        int r = Mathf.Clamp(radiusCells, 1, N / 4);

        for (int y = -r; y <= r; y++)
        {
            int yy = gy + y;
            if (yy < 0 || yy >= N) continue;
            for (int x = -r; x <= r; x++)
            {
                int xx = gx + x;
                if (xx < 0 || xx >= N) continue;
                float falloff = 1f - Mathf.Clamp01(new Vector2(x, y).magnitude / r);
                h[xy(xx, yy)] += strength * falloff;
            }
        }
    }

    // --------- Internos ---------

    void BuildMesh()
    {
        var mf = GetComponent<MeshFilter>();
        if (mesh == null) { mesh = new Mesh(); mesh.name = "ShallowWaterMesh"; }
        mf.sharedMesh = mesh;

        N = resolution;
        int vCount = N * N;
        baseVerts = new Vector3[vCount];
        workVerts = new Vector3[vCount];
        workNormals = new Vector3[vCount];
        dx = Mathf.Min(size.x, size.y) / (N - 1);
        invDx2 = 1f / (dx * dx);

        int quads = (N - 1) * (N - 1);
        int[] tris = new int[quads * 6];

        int ti = 0;
        int idx = 0;
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float fx = (x / (float)(N - 1) - 0.5f) * size.x;
                float fz = (y / (float)(N - 1) - 0.5f) * size.y;
                baseVerts[idx] = new Vector3(fx, 0f, fz);
                idx++;
            }
        }

        for (int y = 0; y < N - 1; y++)
        {
            for (int x = 0; x < N - 1; x++)
            {
                int i = y * N + x;
                tris[ti++] = i;
                tris[ti++] = i + N;
                tris[ti++] = i + 1;

                tris[ti++] = i + 1;
                tris[ti++] = i + N;
                tris[ti++] = i + N + 1;
            }
        }

        mesh.Clear();
        mesh.vertices = baseVerts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    void InitSim()
    {
        N = resolution;
        if (N < 2) N = 2;
        int count = N * N;
        h = new float[count];
        hPrev = new float[count];
    }

    void Simulate(float dt)
    {
        if (h == null) return;
        int sub = Mathf.Max(1, simSubsteps);
        float subDt = dt / sub;

        // Parámetros discretos
        float c2 = waveSpeed * waveSpeed;
        float a = (1f - damping); // amortiguación simple

        for (int s = 0; s < sub; s++)
        {
            // paso de onda 2D: hNext = 2h - hPrev + c^2 dt^2 Laplaciano(h)
            for (int y = 1; y < N - 1; y++)
            {
                for (int x = 1; x < N - 1; x++)
                {
                    int i = xy(x, y);
                    float lap =
                        (h[xy(x - 1, y)] + h[xy(x + 1, y)] + h[xy(x, y - 1)] + h[xy(x, y + 1)] - 4f * h[i]) * invDx2;

                    float hNext = (2f - damping) * h[i] - (1f - damping) * hPrev[i] + c2 * (subDt * subDt) * lap;
                    hPrev[i] = h[i];
                    h[i] = hNext * a;
                }
            }
            // bordes: amortiguar
            for (int x = 0; x < N; x++) { h[xy(x, 0)] *= a; h[xy(x, N - 1)] *= a; }
            for (int y = 0; y < N; y++) { h[xy(0, y)] *= a; h[xy(N - 1, y)] *= a; }
        }
    }

    void UpdateMesh(float level)
    {
        if (mesh == null || baseVerts == null) return;

        int count = baseVerts.Length;
        for (int i = 0; i < count; i++)
        {
            Vector3 v = baseVerts[i];
            v.y = level + h[i] * heightScale;
            workVerts[i] = v;
        }

        // Normales por diferencias finitas
        for (int y = 1; y < N - 1; y++)
        {
            for (int x = 1; x < N - 1; x++)
            {
                int i = xy(x, y);
                float hx = (h[xy(x + 1, y)] - h[xy(x - 1, y)]) * 0.5f;
                float hz = (h[xy(x, y + 1)] - h[xy(x, y - 1)]) * 0.5f;
                Vector3 n = new Vector3(-hx, 1f / heightScale, -hz).normalized;
                workNormals[i] = n;
            }
        }

        mesh.vertices = workVerts;
        mesh.normals = workNormals;
        mesh.RecalculateBounds();
    }

    // Bilineal en grid local [-size/2, size/2]
    void GridBilinear(Vector2 localXZ, out float hVal, out Vector2 grad)
    {
        float u = Mathf.Clamp01((localXZ.x / size.x) + 0.5f);
        float v = Mathf.Clamp01((localXZ.y / size.y) + 0.5f);
        float gx = u * (N - 1);
        float gy = v * (N - 1);
        int x0 = Mathf.Clamp(Mathf.FloorToInt(gx), 0, N - 2);
        int y0 = Mathf.Clamp(Mathf.FloorToInt(gy), 0, N - 2);
        float tx = gx - x0;
        float ty = gy - y0;

        int i00 = xy(x0, y0);
        int i10 = xy(x0 + 1, y0);
        int i01 = xy(x0, y0 + 1);
        int i11 = xy(x0 + 1, y0 + 1);

        float h00 = h[i00], h10 = h[i10], h01 = h[i01], h11 = h[i11];
        float hx0 = Mathf.Lerp(h00, h10, tx);
        float hx1 = Mathf.Lerp(h01, h11, tx);
        hVal = Mathf.Lerp(hx0, hx1, ty);

        // grad aproximado en celda
        float dhdx = ((h10 - h00) * (1 - ty) + (h11 - h01) * ty) / dx;
        float dhdz = ((h01 - h00) * (1 - tx) + (h11 - h10) * tx) / dx;
        grad = new Vector2(-dhdx, -dhdz); // flujo “cuesta abajo”
    }

    Vector2 WorldToLocalXZ(Vector3 world)
    {
        Vector3 local = transform.InverseTransformPoint(world);
        return new Vector2(local.x, local.z);
    }
}
