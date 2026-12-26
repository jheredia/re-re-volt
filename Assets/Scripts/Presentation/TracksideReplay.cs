using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    /// <summary>Editable camera positions and recording zones in replay order.</summary>
    [DisallowMultipleComponent]
    public sealed class TracksideReplay : MonoBehaviour
    {
        [Serializable]
        public sealed class Shot
        {
            [SerializeField] private Transform cameraPosition;
            [SerializeField] private Bounds recordingZone;
            [SerializeField, Range(20f, 95f)] private float fieldOfView = 45f;

            public Shot(Transform cameraPosition, Bounds recordingZone, float fieldOfView)
            {
                this.cameraPosition = cameraPosition;
                this.recordingZone = recordingZone;
                this.fieldOfView = fieldOfView;
            }

            public Transform CameraPosition => cameraPosition;
            public Bounds RecordingZone => recordingZone;
            public float FieldOfView => fieldOfView;
        }

        [SerializeField] private Shot[] shots = Array.Empty<Shot>();

        public IReadOnlyList<Shot> Shots => shots;

        public void Configure(Shot[] orderedShots) => shots = orderedShots;

        internal int ShotAt(Vector3 position)
        {
            Vector3 localPosition = transform.InverseTransformPoint(position);
            // The downstream camera wins when adjacent recording zones overlap.
            for (int i = shots.Length - 1; i >= 0; i--)
                if (shots[i]?.CameraPosition != null && shots[i].RecordingZone.Contains(localPosition))
                    return i;
            return -1;
        }

        private void OnDrawGizmosSelected()
        {
            Matrix4x4 previousMatrix = Gizmos.matrix;
            Color previousColor = Gizmos.color;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(.34f, .84f, 1f);
            foreach (Shot shot in shots)
            {
                if (shot?.CameraPosition == null) continue;
                Gizmos.DrawWireCube(shot.RecordingZone.center, shot.RecordingZone.size);
                Gizmos.DrawLine(transform.InverseTransformPoint(shot.CameraPosition.position), shot.RecordingZone.center);
            }
            Gizmos.color = previousColor;
            Gizmos.matrix = previousMatrix;
        }
    }
}
