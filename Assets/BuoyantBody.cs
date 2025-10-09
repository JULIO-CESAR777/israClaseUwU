using UnityEngine;

/// Hace flotar un Rigidbody sobre ShallowWaterCPU y lo arrastra con el flujo.
[RequireComponent(typeof(Rigidbody))]
public class BuoyantBody : MonoBehaviour
{
    public ShallowWaterCPU water;
    [Tooltip("Fuerza de empuje vertical.")]
    public float buoyancy = 25f;
    [Tooltip("Arrastre horizontal por seguir el flujo del agua.")]
    public float flowFollow = 8f;
    [Tooltip("Amortiguación general.")]
    public float drag = 1.0f;
    [Tooltip("Profundidad a partir de la cual aplica empuje totalmente.")]
    public float maxSubmerge = 0.5f;

    Rigidbody rb;

    void Awake() => rb = GetComponent<Rigidbody>();

    void FixedUpdate()
    {
        if (!water) return;

        float waterY = water.SampleHeight(transform.position);
        float depth = waterY - transform.position.y; // + si está bajo el agua

        if (depth > 0f)
        {
            float submergence = Mathf.Clamp01(depth / maxSubmerge);
            // Empuje hacia arriba
            rb.AddForce(Vector3.up * (buoyancy * submergence), ForceMode.Acceleration);

            // Arrastre hacia la velocidad del flujo superficial
            Vector3 flow = water.SampleFlow(transform.position);
            Vector3 horizVel = new Vector3(rb.velocity.x, 0f, rb.velocity.z);
            Vector3 target = flow;
            Vector3 diff = (target - horizVel);
            rb.AddForce(diff * flowFollow * submergence, ForceMode.Acceleration);
        }

        // Amortiguación simple
        rb.AddForce(-rb.velocity * drag * Time.fixedDeltaTime, ForceMode.VelocityChange);
    }

    // Salpicar al tocar la superficie
    void OnCollisionEnter(Collision c)
    {
        if (!water) return;
        water.AddDrop(transform.position, -0.4f, 2);
    }
}
