using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Crea un plano y lo deforma con olas de Gerstner en CPU.
/// Úsalo en HDRP con un material Lit transparente + refracción.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Agua : MonoBehaviour
{
    [Header("Mesh")]
    [Tooltip("Tamaño del plano en XZ (metros).")]
    public Vector2 size = new Vector2(50f, 50f);
    [Tooltip("Resolución del plano (más alto = más vértices = más caro).")]
    [Range(2, 512)] public int resolution = 128;

    [Header("Olas (Gerstner)")]
    [Tooltip("Cantidad de ondas a sumar.")]
    [Range(1, 8)] public int waveCount = 4;
    [Tooltip("Amplitud base de las olas.")]
    public float amplitude = 0.4f;
    [Tooltip("Longitud de onda base (metros).")]
    public float wavelength = 8f;
    [Tooltip("Velocidad base (m/s).")]
    public float speed = 1.2f;
    [Tooltip("Agita direcciones con este ángulo (en grados).")]
    [Range(0f, 90f)] public float directionJitter = 25f;
    [Tooltip("Dirección principal del oleaje (en grados, 0=+X, 90=+Z).")]
    public float mainDirection = 45f;
    [Tooltip("Escala horizontal de estiramiento de cresta (0..1).")]
    [Range(0f, 1f)] public float steepness = 0.65f;

    [Header("Offsets animación")]
    public float timeScale = 1f;
    [Tooltip("Semilla para direcciones/variaciones.")]
    public int seed = 1234;

    [Header("Opcional: Interacción")]
    [Tooltip("Si es true, actualiza colisionador para físicas simples.")]
    public bool updateMeshCollider = false;
    private MeshCollider meshCol;

    Mesh mesh;
    Vector3[] baseVerts;
    Vector3[] workVerts;
    Vector3[] workNormals;

    struct Wave
    {
        public Vector2 dir; // normalizada
        public float A;     // amplitud
        public float k;     // número de onda = 2π/λ
        public float c;     // velocidad de fase
        public float phase; // fase inicial
    }
    List<Wave> waves = new();

    void OnEnable()
    {
        BuildMesh();
        BuildWaves();
        if (updateMeshCollider)
        {
            meshCol = GetComponent<MeshCollider>();
            if (!meshCol) meshCol = gameObject.AddComponent<MeshCollider>();
        }
    }

    void OnValidate()
    {
        size.x = Mathf.Max(0.1f, size.x);
        size.y = Mathf.Max(0.1f, size.y);
        resolution = Mathf.Clamp(resolution, 2, 512);
        waveCount = Mathf.Clamp(waveCount, 1, 8);
        if (Application.isPlaying) { BuildMesh(); BuildWaves(); }
        else { BuildMesh(); BuildWaves(); UpdateDeformation(0f); }
    }

    void Update()
    {
        float t = Application.isPlaying ? Time.time : 0f;
        UpdateDeformation(t * timeScale);
    }

    // --- API pública: altura en una posición del mundo ---
    public float SampleHeight(Vector3 worldPos, float t)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos);
        Vector3 disp = GerstnerDisplacement(new Vector2(local.x, local.z), t);
        return transform.TransformPoint(new Vector3(local.x + disp.x, disp.y, local.z + disp.z)).y;
    }

    // -------- Mesh ----------
    void BuildMesh()
    {
        var mf = GetComponent<MeshFilter>();
        if (mesh == null)
        {
            mesh = new Mesh();
            mesh.name = "GerstnerWaterMesh";
            mf.sharedMesh = mesh;
        }

        int vertsPerSide = resolution;
        int vCount = vertsPerSide * vertsPerSide;
        int quads = (vertsPerSide - 1) * (vertsPerSide - 1);

        var verts = new Vector3[vCount];
        var uvs = new Vector2[vCount];
        var tris = new int[quads * 6];

        int idx = 0;
        for (int z = 0; z < vertsPerSide; z++)
        {
            for (int x = 0; x < vertsPerSide; x++)
            {
                float fx = (x / (float)(vertsPerSide - 1) - 0.5f) * size.x;
                float fz = (z / (float)(vertsPerSide - 1) - 0.5f) * size.y;
                verts[idx] = new Vector3(fx, 0f, fz);
                uvs[idx] = new Vector2(x / (float)(vertsPerSide - 1), z / (float)(vertsPerSide - 1));
                idx++;
            }
        }

        int ti = 0;
        for (int z = 0; z < vertsPerSide - 1; z++)
        {
            for (int x = 0; x < vertsPerSide - 1; x++)
            {
                int i = z * vertsPerSide + x;
                tris[ti++] = i;
                tris[ti++] = i + vertsPerSide;
                tris[ti++] = i + 1;

                tris[ti++] = i + 1;
                tris[ti++] = i + vertsPerSide;
                tris[ti++] = i + vertsPerSide + 1;
            }
        }

        mesh.Clear();
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        baseVerts = mesh.vertices;
        workVerts = new Vector3[baseVerts.Length];
        workNormals = new Vector3[baseVerts.Length];
    }

    // -------- Olas ----------
    void BuildWaves()
    {
        var rand = new System.Random(seed);
        waves.Clear();

        for (int i = 0; i < waveCount; i++)
        {
            float angle = mainDirection + RandomRange(rand, -directionJitter, directionJitter);
            Vector2 dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)).normalized;

            float amp = amplitude * Mathf.Lerp(0.6f, 1.2f, (float)rand.NextDouble());
            float lambda = wavelength * Mathf.Lerp(0.6f, 1.4f, (float)rand.NextDouble());
            float k = (2f * Mathf.PI) / Mathf.Max(0.01f, lambda);
            float c = Mathf.Max(0.05f, speed * Mathf.Lerp(0.6f, 1.4f, (float)rand.NextDouble()));

            waves.Add(new Wave
            {
                dir = dir,
                A = amp,
                k = k,
                c = c,
                phase = RandomRange(rand, -Mathf.PI, Mathf.PI)
            });
        }
    }

    // -------- Deformación ----------
    void UpdateDeformation(float t)
    {
        if (mesh == null || baseVerts == null) return;

        for (int i = 0; i < baseVerts.Length; i++)
        {
            Vector3 v = baseVerts[i];
            Vector2 xz = new Vector2(v.x, v.z);
            Vector3 d = GerstnerDisplacement(xz, t);
            workVerts[i] = new Vector3(v.x + d.x, d.y, v.z + d.z);
        }

        // Normales aproximadas (diferencias finitas)
        float eps = Mathf.Min(size.x, size.y) / resolution;
        for (int i = 0; i < baseVerts.Length; i++)
        {
            Vector3 v = baseVerts[i];
            Vector2 xz = new Vector2(v.x, v.z);
            float h = GerstnerDisplacement(xz, t).y;
            float hx = GerstnerDisplacement(xz + new Vector2(eps, 0f), t).y;
            float hz = GerstnerDisplacement(xz + new Vector2(0f, eps), t).y;

            Vector3 dx = new Vector3(eps, hx - h, 0f);
            Vector3 dz = new Vector3(0f, hz - h, eps);
            workNormals[i] = Vector3.Normalize(Vector3.Cross(dz, dx));
        }

        mesh.vertices = workVerts;
        mesh.normals = workNormals;
        mesh.RecalculateBounds();

        if (updateMeshCollider && meshCol != null)
            meshCol.sharedMesh = mesh;
    }

    Vector3 GerstnerDisplacement(Vector2 xz, float t)
    {
        Vector3 sum = Vector3.zero;

        foreach (var w in waves)
        {
            float dot = (w.k) * (Vector2.Dot(w.dir, xz)) - (w.c * w.k * t) + w.phase;
            float Q = steepness / (w.k * w.A * waveCount + 0.0001f); // controla quiebre
            float cos = Mathf.Cos(dot);
            float sin = Mathf.Sin(dot);

            sum.x += (Q * w.A * w.dir.x) * cos;
            sum.z += (Q * w.A * w.dir.y) * cos;
            sum.y += w.A * sin;
        }
        return sum;
    }

    static float RandomRange(System.Random r, float min, float max)
        => min + (float)r.NextDouble() * (max - min);
}
