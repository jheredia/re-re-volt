using System;
using UnityEngine;
using Presentation;
using Weapons;

namespace Core
{
    /// <summary>A trigger and visual for a cycle owned by the configured WeaponManager.</summary>
    public sealed class PickupSpawner : MonoBehaviour
    {
        [SerializeField] private float respawnCooldown = CombatTuning.PickupRespawn;
        private WeaponManager owner;
        private PickupCycle cycle;
        private GameObject visual;
        private Collider trigger;

        public bool IsAvailable => cycle != null && cycle.IsAvailable(owner.SimulationTime);
        public int PickupIndex { get; private set; } = -1;

        public void Configure(WeaponManager manager, int index, Func<int, WeaponKind> draw = null)
        {
            owner = manager;
            PickupIndex = index;
            cycle = new PickupCycle(index, Mathf.Max(.1f, respawnCooldown), draw);
            BoxCollider volume = gameObject.AddComponent<BoxCollider>();
            volume.isTrigger = true;
            volume.size = new Vector3(1.5f, 1.7f, 1.5f);
            trigger = volume;
            visual = owner.Art.BuildPickup(transform);
            Refresh();
            gameObject.AddComponent<NearCameraPresentationOccludable>()
                .Configure(NearCameraOcclusionKind.CombatOrPickup);
        }

        internal bool TryCollect(CombatInventory inventory)
        {
            if (cycle == null || !cycle.TryCollect(inventory, owner.SimulationTime)) return false;
            Refresh();
            return true;
        }

        internal void Step(float delta)
        {
            if (visual == null) return;
            visual.transform.Rotate(0f, 65f * delta, 0f, Space.Self);
            visual.transform.localPosition = Vector3.up * (.1f * Mathf.Sin((float)owner.SimulationTime * 3f));
            Refresh();
        }

        internal void ResetPickup()
        {
            cycle?.Reset();
            Refresh();
        }

        private void Refresh()
        {
            if (visual == null) return;
            bool available = IsAvailable;
            trigger.enabled = available;
            visual.SetActive(available);
        }

        private void OnTriggerEnter(Collider other) => owner?.TryCollect(this, other);
        private void OnTriggerStay(Collider other) => owner?.TryCollect(this, other);

        private void OnDestroy()
        {
            if (owner != null) owner.UnregisterVisualTree(gameObject);
        }
    }
}
