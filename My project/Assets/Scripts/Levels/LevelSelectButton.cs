using TMPro;
using UnityEngine;

/// <summary>
/// One entry on the Level Select page. Wire the Button's OnClick to <see cref="Select"/> in the Inspector.
/// </summary>
public class LevelSelectButton : MonoBehaviour
{
    [SerializeField] private GameUIController ui;
    [SerializeField] private LevelManager levelManager;
    [SerializeField, Min(0)] private int levelIndex;
    [SerializeField] private TMP_Text nameLabel;
    [SerializeField, Tooltip("Optional.")] private TMP_Text descriptionLabel;

    private void OnEnable()
    {
        Level level = levelManager != null ? levelManager.GetLevel(levelIndex) : null;
        if (level == null) return;

        if (nameLabel != null)
            nameLabel.text = $"{levelIndex + 1}. {level.DisplayName}";
        if (descriptionLabel != null)
            descriptionLabel.text = level.Description;
    }

    public void Select()
    {
        if (ui != null)
            ui.SelectLevel(levelIndex);
    }
}
