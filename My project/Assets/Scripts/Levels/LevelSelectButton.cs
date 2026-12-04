using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// One entry on the Level Select page. Wire the Button's OnClick to <see cref="Select"/> in the Inspector.
/// Grows slightly while hovered.
/// </summary>
public class LevelSelectButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private GameUIController ui;
    [SerializeField] private LevelManager levelManager;
    [SerializeField, Min(0)] private int levelIndex;
    [SerializeField] private TMP_Text nameLabel;
    [SerializeField, Tooltip("Optional.")] private TMP_Text descriptionLabel;

    [Header("Hover")]
    [SerializeField, Min(1f), Tooltip("Scale multiplier while hovered.")] private float hoverScale = 1.1f;
    [SerializeField, Min(0.01f), Tooltip("How quickly the button grows/shrinks.")] private float scaleSpeed = 12f;

    private Vector3 baseScale;
    private Vector3 targetScale;

    private void Awake()
    {
        baseScale = transform.localScale;
        targetScale = baseScale;
    }

    private void OnEnable()
    {
        LevelManager.LevelEntry entry = levelManager != null ? levelManager.GetEntry(levelIndex) : null;
        if (entry == null) return;

        if (nameLabel != null)
            nameLabel.text = $"{levelIndex + 1}. {entry.DisplayName}";
        if (descriptionLabel != null)
            descriptionLabel.text = entry.Description;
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
