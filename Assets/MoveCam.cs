using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public class MoveCam : MonoBehaviour
{
    [Header("Puntos y cámara")]
    public Transform[] pos;
    public Transform cam;

    [Header("Tiempos")]
    [SerializeField] private float timeBetweenCuts = 3f;   // Antes de cambiar de toma
    [SerializeField] private float fadeDuration = 0.6f;  // Duración del fade

    [Header("Exposición")]
    [SerializeField] private float fadeOutExposure = -8f;  // A dónde “oscurecer” al hacer fade-out

    private int actualPos = 0;

    private Volume vol;
    private ColorAdjustments colorAdjustments;
    private float originalPostExposure;

    private void Start()
    {
        // Validaciones básicas
        if (cam == null || pos == null || pos.Length == 0)
        {
            Debug.LogError("[MoveCam] Faltan referencias: asigna 'cam' y al menos un punto en 'pos'.");
            enabled = false;
            return;
        }

        vol = GetComponent<Volume>();
        if (vol == null)
        {
            Debug.LogError("[MoveCam] No hay Volume en este GameObject.");
            enabled = false;
            return;
        }

        // Asegura un perfil instanciado para no modificar el asset original en Editor
        if (vol.sharedProfile != null && vol.profile == null)
            vol.profile = Instantiate(vol.sharedProfile);

        if (!vol.profile.TryGet(out colorAdjustments))
        {
            Debug.LogError("[MoveCam] El Volume Profile no tiene ColorAdjustments.");
            enabled = false;
            return;
        }

        // Asegura que los overrides apliquen
        colorAdjustments.postExposure.overrideState = true;

        originalPostExposure = colorAdjustments.postExposure.value;

        // Coloca la cámara en el primer punto
        cam.SetPositionAndRotation(pos[actualPos].position, pos[actualPos].rotation);

        // Arranca el ciclo
        StartCoroutine(RunCycle());
    }

    private IEnumerator RunCycle()
    {
        while (true)
        {
            // Espera antes de cambiar de toma
            yield return new WaitForSeconds(timeBetweenCuts);

            // Fade out
            yield return FadeExposure(originalPostExposure, fadeOutExposure, fadeDuration);

            // Avanza al siguiente punto
            actualPos = (actualPos + 1) % pos.Length;
            cam.SetPositionAndRotation(pos[actualPos].position, pos[actualPos].rotation);

            // Fade in (regresa a la exposición original)
            yield return FadeExposure(fadeOutExposure, originalPostExposure, fadeDuration);
        }
    }

    private IEnumerator FadeExposure(float from, float to, float duration)
    {
        // Si la duración es 0 o negativa, salta directo
        if (duration <= 0f)
        {
            colorAdjustments.postExposure.value = to;
            yield break;
        }

        float t = 0f;
        colorAdjustments.postExposure.value = from;

        while (t < 1f)
        {
            t += Time.deltaTime / duration;
            colorAdjustments.postExposure.value = Mathf.Lerp(from, to, t);
            yield return null;
        }

        colorAdjustments.postExposure.value = to;
    }
}
