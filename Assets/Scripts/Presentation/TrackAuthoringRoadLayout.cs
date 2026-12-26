using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    /// <summary>Preserves the imported route's junctions as independently editable scene markers.</summary>
    [DisallowMultipleComponent]
    public sealed class TrackAuthoringRoadLayout : MonoBehaviour
    {
        [Serializable]
        public sealed class Branch
        {
            [SerializeField] private string id;
            [SerializeField] private Transform roadGroup;
            [SerializeField] private int splitPieceId;
            [SerializeField] private Transform splitSocket;
            [SerializeField] private int mergePieceId;
            [SerializeField] private Transform mergeSocket;

            public Branch(string id, Transform roadGroup, int splitPieceId, Transform splitSocket,
                int mergePieceId, Transform mergeSocket)
            {
                this.id = id;
                this.roadGroup = roadGroup;
                this.splitPieceId = splitPieceId;
                this.splitSocket = splitSocket;
                this.mergePieceId = mergePieceId;
                this.mergeSocket = mergeSocket;
            }

            public string Id => id;
            public Transform RoadGroup => roadGroup;
            public int SplitPieceId => splitPieceId;
            public Transform SplitSocket => splitSocket;
            public int MergePieceId => mergePieceId;
            public Transform MergeSocket => mergeSocket;
        }

        [SerializeField] private int startPieceId;
        [SerializeField] private int finishPieceId;
        [SerializeField] private Branch[] branches = Array.Empty<Branch>();

        public int StartPieceId => startPieceId;
        public int FinishPieceId => finishPieceId;
        public IReadOnlyList<Branch> Branches => branches;

        public void Configure(int startId, int finishId, Branch[] routeBranches)
        {
            startPieceId = startId;
            finishPieceId = finishId;
            branches = routeBranches;
        }

        private void OnDrawGizmosSelected()
        {
            Color previous = Gizmos.color;
            foreach (Branch branch in branches)
            {
                if (branch == null) continue;
                DrawJunction(branch.SplitSocket, Color.cyan);
                DrawJunction(branch.MergeSocket, Color.magenta);
            }
            Gizmos.color = previous;
        }

        private static void DrawJunction(Transform socket, Color color)
        {
            if (socket == null) return;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(socket.position, .6f);
            Gizmos.DrawRay(socket.position, socket.forward * 2f);
        }
    }
}
