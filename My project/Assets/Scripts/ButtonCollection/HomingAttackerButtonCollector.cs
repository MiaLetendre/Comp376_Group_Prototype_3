using UnityEngine;

/// <summary>
/// Red attacker button that ignores gravity and chases the needle tip at a per-spawn speed.
/// Wrapping, damage, knockback and clash visuals are inherited from <see cref="AttackerButtonCollector"/>.
/// </summary>
[DisallowMultipleComponent]
public class HomingAttackerButtonCollector : AttackerButtonCollector
{
    [SerializeField, Tooltip("Chase speed (world units/sec), rolled once per spawn between x and y.")]
    private Vector2 speedRange = new Vector2(1.5f, 3.5f);

    private Rigidbody2D body;
    private float speed;

    protected override void OnButtonSpawned()
    {
        base.OnButtonSpawned();

        body = GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.gravityScale = 0f;
        }

        speed = Random.Range(Mathf.Min(speedRange.x, speedRange.y), Mathf.Max(speedRange.x, speedRange.y));
    }

    private void FixedUpdate()
    {
        if (body == null) return;

        // Stop while paused (the needle manager is disabled) or once the needle is gone.
        if (NeedleManager == null || !NeedleManager.isActiveAndEnabled || !NeedleManager.IsNeedleAlive())
        {
            body.linearVelocity = Vector2.zero;
            return;
        }

        Vector2 toTip = (Vector2)NeedleManager.GetNeedleHeadPosition() - body.position;
        body.linearVelocity = toTip.sqrMagnitude > 0.0001f ? toTip.normalized * speed : Vector2.zero;
    }
}
