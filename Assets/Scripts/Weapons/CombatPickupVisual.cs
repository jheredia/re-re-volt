using UnityEngine;

namespace Weapons
{
    /// <summary>Reveals the crate when the existing pickup owner marks it available.</summary>
    public sealed class CombatPickupVisual : MonoBehaviour
    {
        private const float RevealSeconds = .28f;
        private Vector3 restScale;
        private float revealRemaining;

        private void Awake() => restScale = transform.localScale;

        private void OnEnable()
        {
            revealRemaining = RevealSeconds;
            transform.localScale = restScale * .36f;
        }

        private void Update()
        {
            if (revealRemaining <= 0f) return;
            revealRemaining = Mathf.Max(0f, revealRemaining - Time.deltaTime);
            float progress = 1f - revealRemaining / RevealSeconds;
            float settle = 1f - (1f - progress) * (1f - progress);
            float lift = .19f * Mathf.Sin(progress * Mathf.PI);
            transform.localScale = restScale * (Mathf.Lerp(.36f, 1f, settle) + lift);
        }
    }
}
