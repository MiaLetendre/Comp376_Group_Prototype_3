using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One entry on the Level Select page. Wire the Button's OnClick to <see cref="Select"/> in the Inspector.
/// Grows slightly while hovered.
/// </summary>
public class LevelSelectButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private GameUIController ui;
    [SerializeField, Min(0)] private int levelIndex;

    [Header("Hover")]
    [SerializeField, Min(1f), Tooltip("Scale multiplier while hovered.")] private float hoverScale = 1.1f;
    [SerializeField, Min(0.01f), Tooltip("How quickly the button grows/shrinks.")] private float scaleSpeed = 12f;

    [Header("Completion Look")]
    [SerializeField, Tooltip("The level's picture. Shown near-black until the level is completed this session.")]
    private Image image;
    [SerializeField] private Color uncompletedColor = new Color(0.08f, 0.08f, 0.08f, 1f);

    private Vector3 baseScale;
    private Vector3 targetScale;
    private Color normalColor = Color.white;

    private void Reset()
    {
        image = GetComponent<Image>();
    }

    private void Awake()
    {
        baseScale = transform.localScale;
        targetScale = baseScale;

        if (image == null)
            image = GetComponent<Image>();
        if (image != null)
            normalColor = image.color;
    }

    private void OnEnable()
    {
        if (image != null)
            image.color = LevelManager.IsLevelCompleted(levelIndex) ? normalColor : uncompletedColor;
    }

    private void OnDisable()
    {
        targetScale = baseScale;
        transform.localScale = baseScale;
    }

    private void Update()
    {
        float t = 1f - Mathf.Exp(-scaleSpeed * Time.unscaledDeltaTime);
        transform.localScale = Vector3.Lerp(transform.localScale, targetScale, t);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        targetScale = baseScale * hoverScale;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        targetScale = baseScale;
    }

    public void Select()
    {
        if (ui != null)
            ui.SelectLevel(levelIndex);
    }
}
