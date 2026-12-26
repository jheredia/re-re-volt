using System;
using System.Collections.Generic;
using UnityEngine;

namespace Vehicle
{
    /// <summary>Imported body meshes and paint assignments for one visual family.</summary>
    public sealed class VehicleArtDefinition : ScriptableObject
    {
        [Serializable]
        public struct Part
        {
            public Mesh Mesh;
            public Color Color;
            public bool TintWithDriver;
        }

        [SerializeField] private Part[] parts = Array.Empty<Part>();

        public IReadOnlyList<Part> Parts => parts;

        public void Configure(Part[] authoredParts) => parts = authoredParts;
    }
}
