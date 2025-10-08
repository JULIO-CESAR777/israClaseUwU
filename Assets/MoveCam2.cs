using System.Collections;
using UnityEditor.VersionControl;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public class MoveCam2 : MonoBehaviour
{

    public Transform[] pos;

    public Transform cam;


    [SerializeField] float timeToChange, timeToFade;

    int actualPos;

    float OriginalPostExposure;

    Volume vol;

    ColorAdjustments colorAdjustments;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        vol = GetComponent<Volume>();
        cam.position = pos[actualPos].position;
        cam.rotation = pos[actualPos].rotation;

        if (vol != null)
        {
            if (vol.profile.TryGet(out colorAdjustments))
            {
                OriginalPostExposure = colorAdjustments.postExposure.value;

            }

        }
        StartCoroutine("ChangeCam");
    }

    // Update is called once per frame
    void Update()
    {

    }

    IEnumerator ChangeCam()
    {
        yield return new WaitForSeconds(timeToChange);

        if (vol != null)
        {
            if (vol.profile.TryGet(out colorAdjustments))
            {

                while (colorAdjustments.postExposure.value > -6)
                {

                    colorAdjustments.postExposure.value -= Time.deltaTime * timeToFade;

                    yield return null;
                }

                cam.position = pos[actualPos].position;
                cam.rotation = pos[actualPos].rotation;

                while (colorAdjustments.postExposure.value < OriginalPostExposure)
                {

                    colorAdjustments.postExposure.value += Time.deltaTime * timeToFade;

                    yield return null;
                }



            }

            actualPos++;

            if (actualPos > pos.Length)
            {
                actualPos = 0;

            }

        }

        StartCoroutine("ChangeCam");
    }
}
