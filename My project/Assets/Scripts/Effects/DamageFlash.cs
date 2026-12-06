using System.Collections;
using UnityEngine;

// Flashes the sprite toward a solid colour whenever the button takes a hit (a strike or a wrap).
// The sprite renderer must use the "Damage Flash" material (Assets/Shaders/Damage Flash.mat).
[DisallowMultipleComponent]
public class DamageFlash : MonoBehaviour
{
    private static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");
    private static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");

    [Tooltip("Sprite renderer using the Damage Flash material.")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [Tooltip("Colour the sprite flashes to when hit.")]
    [SerializeField] private Color flashColor = Color.white;
    [Tooltip("How long the flash takes to fade out, in unscaled seconds.")]
    [SerializeField, Min(0.01f)] private float flashTime = 0.25f;

    private StrikeButtonCollector strikeButtonCollector;
    private WrapButtonCollector wrapButtonCollector;
    private Material material;
    private Coroutine flashCoroutine;

    private void Reset()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        strikeButtonCollector = GetComponent<StrikeButtonCollector>();
        wrapButtonCollector = GetComponent<WrapButtonCollector>();

        if (spriteRenderer != null)
        {
            // Per-instance copy so only this button flashes.
            material = spriteRenderer.material;
        }
    }

    private void OnEnable()
    {
        if (strikeButtonCollector != null)
        {
            strikeButtonCollector.OnStrikeCounted += CallDamageFlash;
        }

        if (wrapButtonCollector != null)
        {
            wrapButtonCollector.OnWrapCounted += OnWrapCounted;
        }
    }

    private void OnDisable()
    {
        if (strikeButtonCollector != null)
        {
            strikeButtonCollector.OnStrikeCounted -= CallDamageFlash;
        }

        if (wrapButtonCollector != null)
        {
            wrapButtonCollector.OnWrapCounted -= OnWrapCounted;
        }

        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
            flashCoroutine = null;
        }

        SetFlashAmount(0f);
    }

    private void OnDestroy()
    {
        if (material != null)
        {
            Destroy(material);
        }
    }

    public void CallDamageFlash()
    {
        if (material == null || !isActiveAndEnabled) return;

        // Restart the flash on a new hit instead of running two at once.
        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
        }

        flashCoroutine = StartCoroutine(DamageFlasher());
    }

    private void OnWrapCounted(int wraps)
    {
        CallDamageFlash();
    }

    private IEnumerator DamageFlasher()
    {
        material.SetColor(FlashColorId, flashColor);

        float elapsedTime = 0f;
        while (elapsedTime < flashTime)
        {
            SetFlashAmount(Mathf.Lerp(1f, 0f, elapsedTime / flashTime));
            yield return null;
            // Don't let slow-mo stretch the flash.
            elapsedTime += Time.unscaledDeltaTime;
        }

        SetFlashAmount(0f);
        flashCoroutine = null;
    }

    private void SetFlashAmount(float amount)
    {
        if (material != null)
        {
            material.SetFloat(FlashAmountId, amount);
        }
    }
}
