using UnityEngine;

namespace Presentation
{
    /// <summary>Editable road geometry with scene-local identity and travel-facing sockets.</summary>
    [DisallowMultipleComponent]
    public sealed class TrackAuthoringRoadPiece : MonoBehaviour
    {
        private const float SocketTolerance = .005f;
        private const float DirectionTolerance = .9999f;

        [SerializeField] private int pieceId;
        [SerializeField] private string branchId;
        [SerializeField] private string kitId;
        [SerializeField] private Transform entry;
        [SerializeField] private Transform exit;
        [SerializeField] private float entryWidth;
        [SerializeField] private float exitWidth;
        [SerializeField] private TrackJunctionShape junction;
        [SerializeField, HideInInspector] private TrackAuthoringRoadPiece bankBefore;
        [SerializeField, HideInInspector] private TrackAuthoringRoadPiece bankAfter;

        public int PieceId => pieceId;
        public string BranchId => branchId;
        public string KitId => kitId;
        public Transform Entry => entry;
        public Transform Exit => exit;
        public float EntryWidth => entryWidth;
        public float ExitWidth => exitWidth;
        public TrackJunctionShape Junction => junction;
        public TrackAuthoringRoadPiece BankBefore => bankBefore;
        public TrackAuthoringRoadPiece BankAfter => bankAfter;
        public bool IsReusableBank => TryGetBankSpec(out _);

        public void Configure(int id, string branch, string kit, Transform entrySocket,
            Transform exitSocket, float widthAtEntry, float widthAtExit)
        {
            pieceId = id;
            branchId = branch;
            kitId = kit;
            entry = entrySocket;
            exit = exitSocket;
            entryWidth = widthAtEntry;
            exitWidth = widthAtExit;
        }

        public void SetBankNeighbors(TrackAuthoringRoadPiece before, TrackAuthoringRoadPiece after)
        {
            bankBefore = before;
            bankAfter = after;
        }

        public void SetJunctionShape(TrackJunctionShape shape) => junction = shape;

        public bool CanJoinBankTo(TrackAuthoringRoadPiece next) => TryGetBankJoin(next, out _, out _, out _);

        internal bool TryGetBankSpec(out TrackPieceSpec spec) =>
            InGameTrackKit.TryGet(kitId, out spec) && pieceId == 0 && spec.BankDegrees != 0f;

        internal bool TryGetBankJoin(TrackAuthoringRoadPiece next, out TrackBankProfile departure,
            out TrackBankProfile arrival, out bool flush)
        {
            departure = arrival = default;
            flush = false;
            if (!next || next == this || !TryGetBankSpec(out TrackPieceSpec beforeSpec) ||
                !next.TryGetBankSpec(out TrackPieceSpec afterSpec) || !exit || !next.entry) return false;

            Vector3 beforeRight = exit.TransformVector(Vector3.right);
            Vector3 afterRight = next.entry.TransformVector(Vector3.right);
            Vector3 beforeUp = exit.TransformVector(Vector3.up);
            Vector3 afterUp = next.entry.TransformVector(Vector3.up);
            Vector3 right = beforeRight.normalized;
            float verticalScale = beforeUp.magnitude;
            if (Vector3.Dot(exit.forward, next.entry.forward) < DirectionTolerance ||
                Vector3.Dot(right, afterRight.normalized) < DirectionTolerance ||
                Vector3.Dot(beforeUp.normalized, afterUp.normalized) < DirectionTolerance ||
                Vector3.Dot(beforeUp.normalized, exit.up) < DirectionTolerance ||
                Mathf.Abs(verticalScale - afterUp.magnitude) > SocketTolerance) return false;

            float beforeWidth = exitWidth * beforeRight.magnitude;
            float afterWidth = next.entryWidth * afterRight.magnitude;
            Vector3 delta = next.entry.position - exit.position;
            float afterCenter = Vector3.Dot(delta, right);
            if (beforeWidth <= SocketTolerance || afterWidth <= SocketTolerance ||
                (delta - right * afterCenter).sqrMagnitude > SocketTolerance * SocketTolerance ||
                Mathf.Abs(afterCenter) >= (beforeWidth + afterWidth) * .5f - SocketTolerance) return false;

            flush = Mathf.Abs(beforeWidth - afterWidth) < SocketTolerance && Mathf.Abs(afterCenter) < SocketTolerance;
            // Compute the common profile in world widths and convert its rise back to mesh-local height.
            float beforeSlope = Mathf.Tan(beforeSpec.BankDegrees * Mathf.Deg2Rad) / beforeRight.magnitude;
            float afterSlope = Mathf.Tan(afterSpec.BankDegrees * Mathf.Deg2Rad) / afterRight.magnitude;
            departure = TrackBankProfile.AtJoin(beforeSlope, beforeWidth, afterSlope, afterWidth, afterCenter,
                atEntry: false, flush: flush);
            arrival = TrackBankProfile.AtJoin(beforeSlope, beforeWidth, afterSlope, afterWidth, afterCenter,
                atEntry: true, flush: flush);
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            Color previous = Gizmos.color;
            DrawSocket(entry, entryWidth, Color.cyan);
            DrawSocket(exit, exitWidth, Color.green);
            Gizmos.color = previous;
        }

        private static void DrawSocket(Transform socket, float width, Color color)
        {
            if (socket == null) return;
            Gizmos.color = color;
            Vector3 edge = Vector3.right * (width * .5f);
            Gizmos.DrawLine(socket.TransformPoint(-edge), socket.TransformPoint(edge));
            Gizmos.DrawRay(socket.position, socket.forward * 2f);
        }
    }
}
