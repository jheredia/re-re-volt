using System;
using System.Globalization;
using Core;
using UnityEngine;
using Vehicle;

namespace Presentation
{
    /// <summary>Small storage boundary so demo-flow preferences can be tested without global PlayerPrefs state.</summary>
    public interface ILocalPreferenceStore
    {
        bool TryRead(string key, out string value);
        void Write(string key, string value);
    }

    /// <summary>Runtime adapter for the platform-owned local preference store.</summary>
    public sealed class PlayerPrefsLocalPreferenceStore : ILocalPreferenceStore
    {
        public bool TryRead(string key, out string value)
        {
            if (!PlayerPrefs.HasKey(key))
            {
                value = null;
                return false;
            }

            value = PlayerPrefs.GetString(key);
            return true;
        }

        public void Write(string key, string value)
        {
            PlayerPrefs.SetString(key, value);
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// Versioned, slot-scoped demo preferences. Runtime ownership stays with GameBootstrap and no gameplay state is
    /// serialized. Unknown or corrupt payloads remain in storage until the player makes a new valid selection.
    /// </summary>
    public sealed class DemoFlowPreferences
    {
        [Serializable]
        private sealed class Payload
        {
            public int version;
            public int visualStyle;
            public int[] handlingModels;
            public int[] vehicleFamilies;
            public int cameraMotion;
            public int vehicleMotion;
            public bool hasPresentationResponseSettings;
            public int controllerVibration;
            public bool hasControllerVibration;
            public bool hasAudioMix;
            public int masterVolume;
            public int musicVolume;
            public int effectsVolume;
            public int ambienceVolume;
            public bool hasRaceSfxMix;
            public int motorVolume;
            public int tiresVolume;
            public int impactsVolume;
            public int weaponsVolume;
            public int vfxDensity;
            public bool hasVfxDensitySetting;
            public string trackId;
        }

        public const int CurrentVersion = 4;
        public const string StorageKey = "re-re-volt.demo-flow.preferences";

        private readonly ILocalPreferenceStore store;
        private readonly HandlingModelId[] handlingModels = new HandlingModelId[LocalPlayerRules.MaximumPlayers];
        private readonly VehicleFamilyId[] vehicleFamilies = new VehicleFamilyId[LocalPlayerRules.MaximumPlayers];
        private bool dirty;

        public DemoFlowPreferences(ILocalPreferenceStore preferenceStore)
        {
            store = preferenceStore ?? throw new ArgumentNullException(nameof(preferenceStore));
            ResetToDefaults();
        }

        public VisualStyleMode VisualStyle { get; private set; }
        public PresentationResponseLevel CameraMotion { get; private set; }
        public PresentationResponseLevel VehicleMotion { get; private set; }
        public PresentationResponseLevel ControllerVibration { get; private set; }
        public VfxDensityLevel VfxDensity { get; private set; }
        public int MasterVolume { get; private set; }
        public int MusicVolume { get; private set; }
        public int EffectsVolume { get; private set; }
        public int AmbienceVolume { get; private set; }
        public int MotorVolume { get; private set; }
        public int TiresVolume { get; private set; }
        public int ImpactsVolume { get; private set; }
        public int WeaponsVolume { get; private set; }
        public string TrackId { get; private set; }
        public string RecoveryMessage { get; private set; } = string.Empty;

        public void Load()
        {
            ResetToDefaults();
            RecoveryMessage = string.Empty;
            dirty = false;
            try
            {
                if (!store.TryRead(StorageKey, out string json) || string.IsNullOrWhiteSpace(json)) return;
                LoadJson(json);
            }
            catch (Exception)
            {
                ReportRecovery("LOCAL SETTINGS COULD NOT BE READ — SAFE DEFAULTS ARE ACTIVE");
            }
        }

        private void LoadJson(string json)
        {
            Payload payload;
            try
            {
                payload = JsonUtility.FromJson<Payload>(json);
            }
            catch (Exception)
            {
                ReportRecovery("LOCAL SETTINGS COULD NOT BE READ — SAFE DEFAULTS ARE ACTIVE");
                return;
            }

            if (payload == null || payload.version < 1 || payload.version > CurrentVersion)
            {
                ReportRecovery("LOCAL SETTINGS VERSION WAS NOT RECOGNIZED — SAFE DEFAULTS ARE ACTIVE");
                return;
            }

            bool repaired = false;
            if (Enum.IsDefined(typeof(VisualStyleMode), payload.visualStyle))
                VisualStyle = (VisualStyleMode)payload.visualStyle;
            else
                repaired = true;

            for (int i = 0; i < LocalPlayerRules.MaximumPlayers; i++)
            {
                if (payload.handlingModels != null && i < payload.handlingModels.Length)
                {
                    HandlingModelId savedModel = (HandlingModelId)payload.handlingModels[i];
                    handlingModels[i] = HandlingModelCatalog.ResolveImplementedModel(savedModel);
                    if (!HandlingModelCatalog.IsDefined(savedModel) &&
                        savedModel is not (HandlingModelId.A or HandlingModelId.B)) repaired = true;
                }
                else
                    repaired = true;

                if (payload.vehicleFamilies != null && i < payload.vehicleFamilies.Length &&
                    VehicleFamilyCatalog.IsDefined((VehicleFamilyId)payload.vehicleFamilies[i]))
                    vehicleFamilies[i] = (VehicleFamilyId)payload.vehicleFamilies[i];
                else
                    repaired = true;
            }

            if (payload.version >= 2 && payload.hasPresentationResponseSettings)
            {
                if (IsPresentationLevel(payload.cameraMotion)) CameraMotion = (PresentationResponseLevel)payload.cameraMotion;
                else repaired = true;
                if (IsPresentationLevel(payload.vehicleMotion)) VehicleMotion = (PresentationResponseLevel)payload.vehicleMotion;
                else repaired = true;
            }
            else if (payload.version >= 2)
                repaired = true;

            if (payload.hasControllerVibration)
            {
                if (IsPresentationLevel(payload.controllerVibration))
                    ControllerVibration = (PresentationResponseLevel)payload.controllerVibration;
                else repaired = true;
            }

            if (payload.hasAudioMix)
            {
                MasterVolume = Mathf.Clamp(payload.masterVolume, 0, 100);
                MusicVolume = Mathf.Clamp(payload.musicVolume, 0, 100);
                EffectsVolume = Mathf.Clamp(payload.effectsVolume, 0, 100);
                AmbienceVolume = Mathf.Clamp(payload.ambienceVolume, 0, 100);
            }

            if (payload.hasRaceSfxMix)
            {
                MotorVolume = Mathf.Clamp(payload.motorVolume, 0, 100);
                TiresVolume = Mathf.Clamp(payload.tiresVolume, 0, 100);
                ImpactsVolume = Mathf.Clamp(payload.impactsVolume, 0, 100);
                WeaponsVolume = Mathf.Clamp(payload.weaponsVolume, 0, 100);
            }

            if (payload.version >= 3 && payload.hasVfxDensitySetting)
            {
                if (IsVfxDensity(payload.vfxDensity)) VfxDensity = (VfxDensityLevel)payload.vfxDensity;
                else repaired = true;
            }
            else if (payload.version >= 3)
                repaired = true;

            if (payload.version >= 4)
            {
                if (TrackCatalog.IsLocalAvailable(payload.trackId)) TrackId = payload.trackId;
                else repaired = true;
            }

            if (repaired)
                ReportRecovery("SOME LOCAL SETTINGS WERE INVALID — SAFE DEFAULTS FILLED THE GAPS");
        }

        public HandlingModelId GetHandlingModel(int playerIndex)
        {
            ValidatePlayerIndex(playerIndex);
            return handlingModels[playerIndex];
        }

        /// <summary>The first slot is the canonical selection for a shared local race.</summary>
        public HandlingModelId RaceHandlingModel => handlingModels[0];

        public bool SetRaceHandlingModel(HandlingModelId handlingModel)
        {
            if (!HandlingModelCatalog.IsDefined(handlingModel))
                throw new ArgumentOutOfRangeException(nameof(handlingModel));
            bool changed = false;
            for (int i = 0; i < handlingModels.Length; i++)
            {
                if (handlingModels[i] == handlingModel) continue;
                handlingModels[i] = handlingModel;
                changed = true;
            }
            if (changed) dirty = true;
            return !dirty || Save();
        }

        public VehicleFamilyId GetVehicleFamily(int playerIndex)
        {
            ValidatePlayerIndex(playerIndex);
            return vehicleFamilies[playerIndex];
        }

        public bool SetPlayerSelection(int playerIndex, HandlingModelId handlingModel, VehicleFamilyId vehicleFamily)
        {
            ValidatePlayerIndex(playerIndex);
            if (!HandlingModelCatalog.IsDefined(handlingModel))
                throw new ArgumentOutOfRangeException(nameof(handlingModel));
            if (!VehicleFamilyCatalog.IsDefined(vehicleFamily))
                throw new ArgumentOutOfRangeException(nameof(vehicleFamily));
            if (handlingModels[playerIndex] == handlingModel && vehicleFamilies[playerIndex] == vehicleFamily)
                return !dirty || Save();

            handlingModels[playerIndex] = handlingModel;
            vehicleFamilies[playerIndex] = vehicleFamily;
            dirty = true;
            return Save();
        }

        public bool SetAudioMix(int master, int music, int effects, int ambience)
        {
            master = Mathf.Clamp(master, 0, 100);
            music = Mathf.Clamp(music, 0, 100);
            effects = Mathf.Clamp(effects, 0, 100);
            ambience = Mathf.Clamp(ambience, 0, 100);
            if (MasterVolume == master && MusicVolume == music && EffectsVolume == effects &&
                AmbienceVolume == ambience) return !dirty || Save();
            MasterVolume = master;
            MusicVolume = music;
            EffectsVolume = effects;
            AmbienceVolume = ambience;
            dirty = true;
            return Save();
        }

        public bool SetRaceSfxMix(int motor, int tires, int impacts, int weapons)
        {
            motor = Mathf.Clamp(motor, 0, 100);
            tires = Mathf.Clamp(tires, 0, 100);
            impacts = Mathf.Clamp(impacts, 0, 100);
            weapons = Mathf.Clamp(weapons, 0, 100);
            if (MotorVolume == motor && TiresVolume == tires && ImpactsVolume == impacts &&
                WeaponsVolume == weapons) return !dirty || Save();
            MotorVolume = motor;
            TiresVolume = tires;
            ImpactsVolume = impacts;
            WeaponsVolume = weapons;
            dirty = true;
            return Save();
        }

        internal int GetRaceRecord(string courseKey) => GetRaceRecord(courseKey, out _);

        internal int GetRaceRecord(string courseKey, out int splitCentiseconds)
        {
            splitCentiseconds = 0;
            try
            {
                if (!store.TryRead("after-hours-rc/race-record/" + courseKey, out string value) ||
                    string.IsNullOrEmpty(value)) return 0;
                int separator = value.IndexOf('/');
                ReadOnlySpan<char> total = separator < 0 ? value.AsSpan() : value.AsSpan(0, separator);
                if (!int.TryParse(total, NumberStyles.None, CultureInfo.InvariantCulture, out int record) || record <= 0)
                    return 0;
                if (separator >= 0 && int.TryParse(value.AsSpan(separator + 1), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int split) && split > 0 && split < record)
                    splitCentiseconds = split;
                return record;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        internal void SetRaceRecord(string courseKey, int centiseconds, int splitCentiseconds = 0)
        {
            if (centiseconds <= 0) return;
            int previous = GetRaceRecord(courseKey);
            if (previous > 0 && centiseconds >= previous) return;
            try
            {
                string value = splitCentiseconds > 0 && splitCentiseconds < centiseconds
                    ? FormattableString.Invariant($"{centiseconds}/{splitCentiseconds}")
                    : centiseconds.ToString(CultureInfo.InvariantCulture);
                store.Write("after-hours-rc/race-record/" + courseKey, value);
            }
            catch (Exception)
            {
                ReportRecovery("PERSONAL BEST COULD NOT BE SAVED");
            }
        }

        public bool SetControllerVibration(PresentationResponseLevel level)
        {
            if (!IsPresentationLevel((int)level)) throw new ArgumentOutOfRangeException(nameof(level));
            if (ControllerVibration == level) return !dirty || Save();
            ControllerVibration = level;
            dirty = true;
            return Save();
        }

        public bool SetVisualStyle(VisualStyleMode mode)
        {
            if (!Enum.IsDefined(typeof(VisualStyleMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            if (VisualStyle == mode) return !dirty || Save();
            VisualStyle = mode;
            dirty = true;
            return Save();
        }

        public bool SetPresentationResponseLevels(PresentationResponseLevel cameraMotion,
            PresentationResponseLevel vehicleMotion)
        {
            if (!IsPresentationLevel((int)cameraMotion)) throw new ArgumentOutOfRangeException(nameof(cameraMotion));
            if (!IsPresentationLevel((int)vehicleMotion)) throw new ArgumentOutOfRangeException(nameof(vehicleMotion));
            if (CameraMotion == cameraMotion && VehicleMotion == vehicleMotion) return !dirty || Save();
            CameraMotion = cameraMotion;
            VehicleMotion = vehicleMotion;
            dirty = true;
            return Save();
        }

        public bool SetVfxDensity(VfxDensityLevel vfxDensity)
        {
            if (!IsVfxDensity((int)vfxDensity)) throw new ArgumentOutOfRangeException(nameof(vfxDensity));
            if (VfxDensity == vfxDensity) return !dirty || Save();
            VfxDensity = vfxDensity;
            dirty = true;
            return Save();
        }

        public bool SetTrackId(string trackId)
        {
            if (!TrackCatalog.IsLocalAvailable(trackId)) throw new ArgumentOutOfRangeException(nameof(trackId));
            if (string.Equals(TrackId, trackId, StringComparison.Ordinal)) return !dirty || Save();
            TrackId = trackId;
            dirty = true;
            return Save();
        }

        internal void ReportRecovery(string message)
        {
            RecoveryMessage = string.IsNullOrWhiteSpace(message) ? string.Empty : message.Trim();
        }

        private bool Save()
        {
            Payload payload = new()
            {
                version = CurrentVersion,
                visualStyle = (int)VisualStyle,
                handlingModels = new int[LocalPlayerRules.MaximumPlayers],
                vehicleFamilies = new int[LocalPlayerRules.MaximumPlayers],
                cameraMotion = (int)CameraMotion,
                vehicleMotion = (int)VehicleMotion,
                hasPresentationResponseSettings = true,
                controllerVibration = (int)ControllerVibration,
                hasControllerVibration = true,
                hasAudioMix = true,
                masterVolume = MasterVolume,
                musicVolume = MusicVolume,
                effectsVolume = EffectsVolume,
                ambienceVolume = AmbienceVolume,
                hasRaceSfxMix = true,
                motorVolume = MotorVolume,
                tiresVolume = TiresVolume,
                impactsVolume = ImpactsVolume,
                weaponsVolume = WeaponsVolume,
                vfxDensity = (int)VfxDensity,
                hasVfxDensitySetting = true,
                trackId = TrackId
            };
            for (int i = 0; i < LocalPlayerRules.MaximumPlayers; i++)
            {
                payload.handlingModels[i] = (int)handlingModels[i];
                payload.vehicleFamilies[i] = (int)vehicleFamilies[i];
            }

            try
            {
                store.Write(StorageKey, JsonUtility.ToJson(payload));
                dirty = false;
                RecoveryMessage = string.Empty;
                return true;
            }
            catch (Exception)
            {
                dirty = true;
                ReportRecovery("LOCAL SETTINGS COULD NOT BE SAVED — THIS SESSION CAN CONTINUE");
                return false;
            }
        }

        private void ResetToDefaults()
        {
            VisualStyle = VisualStyleMode.FullInk;
            CameraMotion = PresentationResponseLevel.Full;
            VehicleMotion = PresentationResponseLevel.Full;
            ControllerVibration = PresentationResponseLevel.Full;
            VfxDensity = VfxDensityLevel.Full;
            MasterVolume = EffectsVolume = AmbienceVolume = 100;
            MotorVolume = TiresVolume = ImpactsVolume = WeaponsVolume = 100;
            MusicVolume = 50;
            TrackId = TrackCatalog.SelectableDefault.Id;
            for (int i = 0; i < LocalPlayerRules.MaximumPlayers; i++)
            {
                handlingModels[i] = HandlingModelCatalog.Default;
                vehicleFamilies[i] = VehicleFamilyCatalog.DefaultId;
            }
        }

        private static void ValidatePlayerIndex(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex >= LocalPlayerRules.MaximumPlayers)
                throw new ArgumentOutOfRangeException(nameof(playerIndex));
        }

        private static bool IsPresentationLevel(int value) =>
            Enum.IsDefined(typeof(PresentationResponseLevel), value);

        private static bool IsVfxDensity(int value) => Enum.IsDefined(typeof(VfxDensityLevel), value);
    }
}
