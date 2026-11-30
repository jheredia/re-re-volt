using UnityEngine;

namespace Presentation
{
    /// <summary>Editable road geometry with scene-local identity and travel-facing sockets.</summary>
    [DisallowMultipleComponent]
    public sealed class TrackAuthoringRoadPiece : MonoBehaviour
    {
        [SerializeField] private int pieceId;
        [SerializeField] private string branchId;
        [SerializeField] private string kitId;
        [SerializeField] private Transform entry;
        [SerializeField] private Transform exit;
        [SerializeField] private float entryWidth;
        [SerializeField] private float exitWidth;

        public int PieceId => pieceId;
        public string BranchId => branchId;
        public string KitId => kitId;
        public Transform Entry => entry;
        public Transform Exit => exit;
        public float EntryWidth => entryWidth;
        public float ExitWidth => exitWidth;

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
