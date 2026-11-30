using UnityEngine;
using Weapons;

namespace ReReVolt.Online.Unity
{
    /// <summary>Host physics trigger and readable world marker for one authored pickup site.</summary>
    public sealed class OnlineHostPickup : MonoBehaviour
    {
        private OnlineRaceHostWorld owner;
        private CombatWeaponArt art;
        private BoxCollider trigger;
        private GameObject visual;
        private int index;

        public void Initialize(OnlineRaceHostWorld host, int pickupIndex, Vector3 position,
            CombatWeaponArt weaponArt)
        {
            if (owner != null) throw new System.InvalidOperationException("Pickup is already initialized.");
            owner = host != null ? host : throw new System.ArgumentNullException(nameof(host));
            index = pickupIndex;
            art = weaponArt;
            transform.position = position;
            trigger = gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.5f, 1.7f, 1.5f);

            visual = art.BuildPickup(transform);
            Refresh(false);
        }

        public void Refresh(bool available)
        {
            if (trigger.enabled == available) return;
            trigger.enabled = available;
            visual.SetActive(available);
        }

        private void OnTriggerEnter(Collider other) => owner?.TryCollectPickup(index, other);
        private void OnTriggerStay(Collider other) => owner?.TryCollectPickup(index, other);

        private void OnDestroy() => art?.UnregisterTree(gameObject);
    }
}
