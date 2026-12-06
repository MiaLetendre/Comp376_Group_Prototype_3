using System.Collections;
using UnityEngine;

// Briefly flashes the screen vignette whenever the needle takes damage.
[DisallowMultipleComponent]
public class NeedleDamageVignetteFlash : MonoBehaviour
{
    [Tooltip("The SpriteRenderer used to display the damage vignette.")]
    [SerializeField] private SpriteRenderer vignetteRenderer;
    [Tooltip("Needle whose damage triggers the flash.")]
    [SerializeField] private NeedleManager needleManager;
    [Tooltip("Vignette alpha at the start of the flash.")]
    [SerializeField, Range(0f, 1f)] private float peakAlpha = 0.6f;
    [Tooltip("How long the flash takes to fade out, in unscaled seconds.")]
    [SerializeField, Min(0.01f)] private float flashTime = 0.35f;

    private Coroutine flashCoroutine;

    private void Reset()
    {
        vignetteRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        SetAlpha(0f);
    }

    private void OnEnable()
    {
        if (needleManager == null)
        {
            Debug.LogError("NeedleDamageVignetteFlash needs a NeedleManager assigned.", this);
            return;
        }

        needleManager.OnDamageTaken += Flash;
    }

    private void OnDisable()
    {
        if (needleManager != null)
        {
            needleManager.OnDamageTaken -= Flash;
        }

        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
            flashCoroutine = null;
        }

        SetAlpha(0f);
    }

    private void Flash()
    {
        if (vignetteRenderer == null || !isActiveAndEnabled) return;

        // Restart the flash on a new hit instead of running two at once.
        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
        }

        flashCoroutine = StartCoroutine(Flasher());
    }

    private IEnumerator Flasher()
    {
        float elapsedTime = 0f;
        while (elapsedTime < flashTime)
        {
            SetAlpha(Mathf.Lerp(peakAlpha, 0f, elapsedTime / flashTime));
            yield return null;
            // Don't let slow-mo stretch the flash.
            elapsedTime += Time.unscaledDeltaTime;
        }

        SetAlpha(0f);
        flashCoroutine = null;
    }

    private void SetAlpha(float alpha)
    {
        if (vignetteRenderer == null) return;

        Color color = vignetteRenderer.color;
        color.a = alpha;
        vignetteRenderer.color = color;
    }
}
