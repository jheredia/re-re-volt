using System;
using System.Collections.Generic;
using Presentation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Weapons
{
    /// <summary>Shared, collider-free combat art for split-screen and online presentation.</summary>
    public sealed class CombatWeaponArt
    {
        private const string ResourcePath = "WeaponArt/ClubWeapons";
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static Dictionary<string, Mesh> meshes;

        private readonly VisualStyleController style;
        private readonly MaterialPropertyBlock colors = new();
        private readonly Material amber = Resources.Load<Material>("WeaponArt/AmberPlastic");
        private readonly Material violet = Resources.Load<Material>("WeaponArt/VioletPlastic");
        private readonly Material foil = Resources.Load<Material>("WeaponArt/WarmFoil");
        private readonly Material ink = Resources.Load<Material>("WeaponArt/BlackberryOil");
        private readonly Material rocketPaper = Resources.Load<Material>("WeaponArt/RocketPaper");
        private readonly Material guideWood = Resources.Load<Material>("WeaponArt/RocketGuideWood");
        private readonly Material spinnerPlastic = Resources.Load<Material>("WeaponArt/SpinnerPlastic");
        private readonly Material oilCanMetal = Resources.Load<Material>("WeaponArt/OilCanMetal");

        public CombatWeaponArt(VisualStyleController style) => this.style = style;

        internal static Mesh GetMesh(string name)
        {
            if (meshes == null)
            {
                meshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
                foreach (Mesh mesh in Resources.LoadAll<Mesh>(ResourcePath))
                    meshes.Add(mesh.name, mesh);
            }

            if (meshes.TryGetValue(name, out Mesh part)) return part;
            throw new InvalidOperationException($"Missing Blender mesh {name} in Resources/{ResourcePath}.");
        }

        public Transform BuildLive(Transform parent, WeaponKind kind, float oilRadius)
        {
            if (kind == WeaponKind.Bolt)
            {
                BuildFirework(parent, 1f);
                Part(parent, "Firework wrapper print", "RocketPrint", Vector3.zero, Vector3.one, ink, outline: false);
                Part(parent, "Firework ember", "FireworkEmber", Vector3.back * .46f,
                    Vector3.one * .27f, amber).localRotation = Quaternion.Euler(0f, 0f, 20f);
                return null;
            }

            if (kind == WeaponKind.Spinner)
            {
                Transform rotor = new GameObject("Fidget spinner rotor").transform;
                rotor.SetParent(parent, false);
                Part(rotor, "Molded three-lobe shell", "SpinnerBody", Vector3.zero, Vector3.one, spinnerPlastic);
                Part(rotor, "Press-fit weights", "SpinnerWeights", Vector3.zero, Vector3.one, oilCanMetal);
                Part(rotor, "Bearing seals and monogram", "SpinnerSeals", Vector3.zero, Vector3.one, ink, outline: false);
                Part(rotor, "Thumb caps and pad print", "SpinnerCaps", Vector3.zero, Vector3.one, foil, outline: false);
                return rotor;
            }

            float diameter = oilRadius * 2f;
            Part(parent, "Oil warning ring", "OilCaution", Vector3.up * .038f,
                new Vector3(diameter, .08f, diameter), violet, outline: false);
            Part(parent, "Oil dark puddle", "OilPool", Vector3.up * .025f,
                new Vector3(diameter * .93f, .035f, diameter * .93f), ink);
            Transform can = new GameObject("Deployed oil can").transform;
            can.SetParent(parent, false);
            BuildOilCan(can, .79f);
            return can;
        }

        public static Quaternion LiveRotation(WeaponKind kind, Vector3 direction) => kind switch
        {
            WeaponKind.Bolt => Quaternion.LookRotation(direction),
            WeaponKind.Oil => CombatWeaponPlacement.OilRotation(direction),
            _ => Quaternion.identity
        };

        public static void ShowSpinnerRotation(Transform rotor, float age)
        {
            if (rotor != null) rotor.localRotation = Quaternion.AngleAxis(age * 810f, Vector3.up);
        }

        public static Quaternion SmoothFireworkRotation(Quaternion rotation, Vector3 direction, float delta)
        {
            float blend = 1f - Mathf.Exp(-24f * delta);
            return Quaternion.SlerpUnclamped(rotation, Quaternion.LookRotation(direction), blend);
        }

        public static void ShowOilArming(Transform can, float age, float armingDelay)
        {
            float progress = armingDelay > 0f ? Mathf.Clamp01(age / armingDelay) : 1f;
            can.SetLocalPositionAndRotation(new Vector3(-.69f, Mathf.Lerp(.72f, .34f, progress), .12f),
                Quaternion.Euler(0f, -22f, Mathf.Lerp(-24f, -77f, progress)));
        }

        private void BuildFirework(Transform parent, float scale)
        {
            Vector3 size = Vector3.one * scale;
            Part(parent, "Firework paper wrapper", "RocketWrapper", Vector3.zero, size, foil);
            Part(parent, "Firework red cone", "RocketCap", Vector3.zero, size, rocketPaper);
            Part(parent, "Firework wooden guide", "RocketStick", Vector3.zero, size, guideWood);
        }

        private void BuildOilCan(Transform parent, float scale)
        {
            Vector3 size = Vector3.one * scale;
            Part(parent, "Oil can reservoir", "OilCanBody", Vector3.zero, size, violet);
            Part(parent, "Oil can spout, handle and stencil", "OilCanTrim", Vector3.zero, size, oilCanMetal);
        }

        internal void BuildDisruption(Transform parent, WeaponKind kind)
        {
            bool bolt = kind == WeaponKind.Bolt;
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f;
                Vector3 radial = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                Transform piece = Part(parent, bolt ? $"Firework burst ember {i + 1}" : $"Oil skid drop {i + 1}",
                    bolt ? "FireworkEmber" : "OilDroplet",
                    radial * (bolt ? .82f : .76f) + Vector3.up * (bolt ? 1.08f : .72f + i * .1f),
                    bolt ? new Vector3(.28f, .2f, .72f) : new Vector3(.34f, .5f, .2f),
                    bolt ? i == 1 ? foil : amber : violet);
                piece.localRotation = Quaternion.Euler(0f, angle, i == 1 ? -24f : 24f);
            }
        }

        public void BuildBurst(Transform parent, WeaponKind kind)
        {
            if (kind == WeaponKind.Spinner)
            {
                for (int i = 0; i < 3; i++)
                {
                    Quaternion turn = Quaternion.Euler(0f, i * 120f, 0f);
                    Part(parent, "Spinner ricochet chip", "RicochetChip",
                        turn * new Vector3(0f, .13f, .36f), new Vector3(.28f, .2f, .62f),
                        i == 1 ? foil : spinnerPlastic).localRotation = turn * Quaternion.Euler(-34f, 0f, 0f);
                }
                return;
            }

            bool bolt = kind == WeaponKind.Bolt;
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f;
                Vector3 radial = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                Transform piece = Part(parent, bolt ? $"Firework impact streamer {i + 1}" : $"Oil pulse drop {i + 1}",
                    bolt ? "FireworkBurst" : "OilSplash", radial * .36f + Vector3.up * .12f,
                    bolt ? new Vector3(.27f, .18f, .81f) : new Vector3(.6f, .24f, .45f),
                    i == 1 ? foil : bolt ? amber : violet);
                piece.localRotation = Quaternion.Euler(0f, angle, 0f);
            }
        }

        public GameObject BuildPickup(Transform parent)
        {
            Transform crate = Part(parent, "Pickup box", "PickupShell", Vector3.zero, Vector3.one * .88f, amber);
            Part(crate, "Question marks", "PickupQuestion", Vector3.zero, Vector3.one, ink, outline: false);
            return crate.gameObject;
        }

        private Transform Part(Transform parent, string label, string meshName,
            Vector3 position, Vector3 scale, Material material, bool outline = true)
        {
            var part = new GameObject(label);
            Transform transform = part.transform;
            transform.SetParent(parent, false);
            transform.localPosition = position;
            transform.localScale = scale;
            MeshRenderer renderer = AddMesh(part, GetMesh(meshName), material, style, outline);
            ApplyColors(renderer, material);
            return transform;
        }

        private void ApplyColors(Renderer renderer, Material material)
        {
            // The Metal SRP batcher can reuse the first InkLit material's palette across these meshes.
            colors.SetColor(BaseColor, material.GetColor(BaseColor));
            colors.SetColor(EmissionColor, material.GetColor(EmissionColor));
            renderer.SetPropertyBlock(colors);
        }

        internal static MeshRenderer AddMesh(GameObject target, Mesh mesh, Material material,
            VisualStyleController style, bool outline)
        {
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = target.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            style?.RegisterRenderer(renderer, outline, outlineWidth: .014f);
            return renderer;
        }

        public void UnregisterTree(GameObject root)
        {
            if (style == null || root == null) return;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                style.UnregisterRenderer(renderer);
        }

    }
}
