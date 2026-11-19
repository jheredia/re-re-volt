using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Vehicle
{
    [RequireComponent(typeof(Camera))]
    public sealed class ChaseCamera : MonoBehaviour
    {
        private const float CameraClearance = .23f;
        private readonly RaycastHit[] obstructionHits = new RaycastHit[24];
        [SerializeField] private Vector3 offset = new Vector3(0f, 3f, -5f);
        [SerializeField] private float followSharpness = 9f;
        private Transform target;
        private Vector3 presentationPositionOffset;
        private Vector3 presentationLookOffset;
        private float baselineFieldOfView;
        public Camera Camera { get; private set; }
        public Transform FollowTarget => target;

        private void Awake()
        {
            Camera = GetComponent<Camera>();
            UniversalAdditionalCameraData cameraData = Camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            baselineFieldOfView = Camera.fieldOfView;
        }

        public void Initialize(Transform vehicle)
        {
            target = vehicle;
            SnapToTarget();
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            transform.position = ClearPosition(DesiredPosition());
            LookAtTarget();
        }

        public float BaselineFieldOfView => baselineFieldOfView;

        public void SetPresentationResponse(Vector3 positionOffset, Vector3 lookOffset, float fieldOfView)
        {
            presentationPositionOffset = positionOffset;
            presentationLookOffset = lookOffset;
            Camera.fieldOfView = fieldOfView;
        }

        public void ClearPresentationResponse()
        {
            presentationPositionOffset = Vector3.zero;
            presentationLookOffset = Vector3.zero;
            Camera.fieldOfView = baselineFieldOfView;
        }

        private void LateUpdate()
        {
            if (target == null) return;
            Vector3 position = Vector3.Lerp(transform.position, DesiredPosition(),
                1f - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime));
            transform.position = ClearPosition(position);
            LookAtTarget();
        }

        private Vector3 ClearPosition(Vector3 desired)
        {
            Vector3 focus = target.position + Vector3.up * .4f;
            Vector3 delta = desired - focus;
            float distance = delta.magnitude;
            if (distance < .01f) return desired;
            Vector3 direction = delta / distance;
            int count = Physics.SphereCastNonAlloc(focus, CameraClearance, direction, obstructionHits,
                distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = obstructionHits[i];
                Collider collider = hit.collider;
                if (collider == null || collider.attachedRigidbody != null || collider.transform.IsChildOf(target))
                    continue;
                distance = Mathf.Min(distance, Mathf.Max(.15f, hit.distance - .08f));
            }
            return focus + direction * distance;
        }

        private Vector3 DesiredPosition() => target.position + Quaternion.Euler(0f, target.eulerAngles.y, 0f) * offset + presentationPositionOffset;
        private void LookAtTarget() => transform.LookAt(target.position + Vector3.up * .4f + presentationLookOffset, Vector3.up);
    }
}
