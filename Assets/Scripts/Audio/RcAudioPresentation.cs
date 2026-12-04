using System;
using Core;
using Presentation;
using UnityEngine;
using Vehicle;
using Weapons;

namespace AudioPresentation
{
    /// <summary>
    /// Session-owned, split-screen-safe audio feedback. Uses one central 2D mix and never creates listeners.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RcAudioPresentation : MonoBehaviour
    {
        public const int MaximumOneShotVoices = 6;
        public const int MaximumEngineVoices = LocalPlayerRules.MaximumPlayers;

        [Header("Mix")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = .8f;
        [SerializeField, Range(0f, 1f)] private float cueVolume = .72f;
        [SerializeField, Range(0f, 1f)] private float engineVolume = .18f;

        [Header("Vehicle feedback")]
        [SerializeField, Min(0f)] private float minimumImpactImpulse = .75f;
        [SerializeField, Min(.01f)] private float fullImpactImpulse = 8f;
        [SerializeField, Min(0f)] private float impactCooldown = .14f;
        [SerializeField, Min(1f)] private float referenceTopSpeedKph = 90f;

        private readonly AudioSource[] oneShotSources = new AudioSource[MaximumOneShotVoices];
        private readonly float[] oneShotBusyUntil = new float[MaximumOneShotVoices];
        private readonly float[] oneShotStartedAt = new float[MaximumOneShotVoices];
        private readonly int[] oneShotPriorities = new int[MaximumOneShotVoices];
        private readonly int[] oneShotRecipients = new int[MaximumOneShotVoices];
        private readonly float[] oneShotGains = new float[MaximumOneShotVoices];
        private readonly bool[] oneShotAmbience = new bool[MaximumOneShotVoices];
        private readonly AudioSource[] engineSources = new AudioSource[MaximumEngineVoices];
        private readonly LocalPlayer[] enginePlayers = new LocalPlayer[MaximumEngineVoices];
        private readonly VehicleImpactAudioEmitter[] impactEmitters =
            new VehicleImpactAudioEmitter[MaximumEngineVoices];
        private readonly bool[] ownsImpactEmitter = new bool[MaximumEngineVoices];
        private readonly float[] nextImpactAt = new float[MaximumEngineVoices];
        private readonly float[] nextSurfaceAt = new float[MaximumEngineVoices];
        private readonly bool[] skidding = new bool[MaximumEngineVoices];
        private readonly Action<WheelHit, float>[] landingCallbacks = new Action<WheelHit, float>[MaximumEngineVoices];
        private readonly Action<Vector3, Vector3>[] scrapeCallbacks = new Action<Vector3, Vector3>[MaximumEngineVoices];
        private readonly Action<RecoveryPresentationPayload>[] recoveryCallbacks =
            new Action<RecoveryPresentationPayload>[MaximumEngineVoices];
        private readonly float[,] nextCueAt = new float[(int)AudioCueId.Count, MaximumEngineVoices + 1];
        private readonly uint[,] cueSequences = new uint[(int)AudioCueId.Count, MaximumEngineVoices + 1];
        private readonly RaycastHit[] surfaceHits = new RaycastHit[16];

        private RaceManager race;
        private VehicleManager vehicles;
        private WeaponManager weapons;
        private LocalRacePresentation presentation;
        private LayerMask? surfaceMask;
        private ProceduralAudioBank bank;
        private GameObject audioRoot;
        private AudioSource musicSource;
        private AudioClip musicClip;
        private bool synthesizeMusic;
        private float masterControl = 1f;
        private float musicControl;
        private float effectsControl = 1f;
        private float ambienceControl = 1f;
        private RaceManager.RaceState onlineSoundState;
        private bool onlineFinalLap;
        private bool configured;
        private bool subscribed;
        private bool audioAvailable;
        private bool wasPaused;
        private AudioCueId ambienceCue = AudioCueId.ClubAmbience;
        private bool onlineMode;
        private int onlineLocalCount;
        private readonly float[] onlineSpeedKph = new float[MaximumEngineVoices];
        private readonly float[] onlineEngineRpm = new float[MaximumEngineVoices];
        private readonly VehicleFamilyId[] onlineFamilies = new VehicleFamilyId[MaximumEngineVoices];
        private float nextAmbienceAt;
        private uint ambienceSequence;

        public bool IsConfigured => configured;
        public bool AudioAvailable => audioAvailable;
        public int GeneratedClipCount => bank?.ClipCount ?? 0;
        public int OneShotVoiceCapacity => oneShotSources.Length;
        public int EngineVoiceCapacity => engineSources.Length;
        public int ActiveEngineVoiceCount { get; private set; }
        public int ImpactEmitterCount { get; private set; }
        public int AcceptedCueCount { get; private set; }
        public int DroppedCueCount { get; private set; }
        public int RequestedCueCount { get; private set; }
        public int StolenCueCount { get; private set; }
        public int CapacityDroppedCueCount { get; private set; }
        public int CooldownDroppedCueCount { get; private set; }
        public int SuppressedCueCount { get; private set; }
        public int SurfaceClassificationMissCount { get; private set; }
        public int OneShotHighWaterCount { get; private set; }
        public int LastCuePlayerIndex { get; private set; } = -1;
        public float CurrentDuckScale { get; private set; } = 1f;
        public AudioCueId LastCue { get; private set; } = AudioCueId.Count;
        public bool IsOnlineRound => onlineMode;

        /// <summary>Loan the existing central mix to one online peer; offline race audio resumes on exit.</summary>
        public void BeginOnlineRound(int localHumanCount)
        {
            if (!configured || onlineMode || localHumanCount < 1 || localHumanCount > MaximumEngineVoices)
                throw new InvalidOperationException("A configured audio session and one to four local racers are required.");
            Unsubscribe();
            for (int i = 0; i < enginePlayers.Length; i++) ReleasePlayer(i);
            ClearTransientAudio();
            for (int i = 0; i < engineSources.Length; i++)
                if (engineSources[i] != null) { engineSources[i].Stop(); engineSources[i].volume = 0f; }
            Array.Clear(onlineSpeedKph, 0, onlineSpeedKph.Length);
            Array.Clear(onlineEngineRpm, 0, onlineEngineRpm.Length);
            Array.Clear(onlineFamilies, 0, onlineFamilies.Length);
            onlineLocalCount = localHumanCount;
            onlineSoundState = RaceManager.RaceState.Countdown;
            onlineFinalLap = false;
            onlineMode = true;
            ActiveEngineVoiceCount = localHumanCount;
            nextAmbienceAt = Time.unscaledTime + 9f;
        }

        public void SetOnlineEngineSpeed(int localIndex, float speedKph)
        {
            if (!onlineMode || localIndex < 0 || localIndex >= onlineLocalCount ||
                float.IsNaN(speedKph) || float.IsInfinity(speedKph)) return;
            onlineSpeedKph[localIndex] = Mathf.Clamp(speedKph, 0f, 250f);
        }

        public void SetOnlineEngineTelemetry(int localIndex, float speedKph, float engineRpm, VehicleFamilyId family)
        {
            SetOnlineEngineSpeed(localIndex, speedKph);
            if (!onlineMode || localIndex < 0 || localIndex >= onlineLocalCount) return;
            onlineEngineRpm[localIndex] = float.IsNaN(engineRpm) || float.IsInfinity(engineRpm) ? 0f : engineRpm;
            onlineFamilies[localIndex] = family;
        }

        public void EndOnlineRound()
        {
            if (!onlineMode) return;
            ClearTransientAudio();
            for (int i = 0; i < engineSources.Length; i++)
                if (engineSources[i] != null) { engineSources[i].Stop(); engineSources[i].volume = 0f; }
            Array.Clear(onlineSpeedKph, 0, onlineSpeedKph.Length);
            Array.Clear(onlineEngineRpm, 0, onlineEngineRpm.Length);
            Array.Clear(onlineFamilies, 0, onlineFamilies.Length);
            onlineMode = false;
            onlineLocalCount = 0;
            ActiveEngineVoiceCount = 0;
            wasPaused = false;
            if (isActiveAndEnabled) { Subscribe(); SynchronizePlayers(); }
        }

        public void Configure(RaceManager raceManager, VehicleManager roster, WeaponManager combat = null,
            LocalRacePresentation racePresentation = null, LayerMask? drivableMask = null)
        {
            if (configured) throw new InvalidOperationException("Audio presentation is already configured.");
            if (raceManager == null) throw new ArgumentNullException(nameof(raceManager));
            if (roster == null) throw new ArgumentNullException(nameof(roster));

            race = raceManager;
            vehicles = roster;
            weapons = combat;
            presentation = racePresentation;
            surfaceMask = drivableMask;
            nextAmbienceAt = Time.unscaledTime + 9f;
            configured = true;

            try
            {
                bank = new ProceduralAudioBank();
                BuildSources();
                audioAvailable = true;
            }
            catch (Exception exception)
            {
                audioAvailable = false;
                bank?.Dispose();
                bank = null;
                ReleaseSourceRoot();
                Debug.LogWarning($"[Audio] Optional procedural audio is unavailable: {exception.Message}", this);
            }

            if (isActiveAndEnabled)
            {
                Subscribe();
                SynchronizePlayers();
            }
        }

        public void EnableClubMusic() => synthesizeMusic = true;

        public void SetMix(float master, float music, float effects, float ambience)
        {
            masterControl = Mathf.Clamp01(master);
            musicControl = Mathf.Clamp01(music);
            effectsControl = Mathf.Clamp01(effects);
            ambienceControl = Mathf.Clamp01(ambience);
            for (int voice = 0; voice < oneShotSources.Length; voice++)
                if (masterControl <= 0f || (oneShotAmbience[voice] ? ambienceControl : effectsControl) <= 0f)
                    ClearVoice(voice);
            RefreshOneShotMix(Time.unscaledTime);
        }

        public void SetOnlineSoundState(RaceManager.RaceState state, bool finalLap)
        {
            if (!onlineMode) return;
            onlineSoundState = state;
            onlineFinalLap = finalLap;
        }

        public void SetVenueAmbience(VenueAmbience ambience)
        {
            AudioCueId nextCue = ambience switch
            {
                VenueAmbience.Rooftop => AudioCueId.RooftopAmbience,
                VenueAmbience.Market => AudioCueId.MarketAmbience,
                VenueAmbience.Patio => AudioCueId.PatioAmbience,
                VenueAmbience.Forest => AudioCueId.ForestAmbience,
                _ => AudioCueId.ClubAmbience
            };
            if (ambienceCue == nextCue) return;
            ambienceCue = nextCue;
            nextAmbienceAt = Time.unscaledTime + 2f;
        }

        public void SetTrackSurfaceMask(LayerMask drivableMask)
        {
            surfaceMask = drivableMask;
        }

        private void BuildSources()
        {
            audioRoot = new GameObject("Stage8_RuntimeAudio");
            audioRoot.transform.SetParent(transform, false);
            for (int i = 0; i < oneShotSources.Length; i++)
                oneShotSources[i] = CreateSource($"OneShot_{i + 1}", false);
            for (int i = 0; i < engineSources.Length; i++)
            {
                AudioSource source = CreateSource($"Engine_{i + 1}", true);
                source.clip = bank.Get(AudioCueId.Engine);
                source.volume = 0f;
                engineSources[i] = source;
            }
        }

        private AudioSource CreateSource(string label, bool loop)
        {
            GameObject sourceObject = new GameObject(label);
            sourceObject.transform.SetParent(audioRoot.transform, false);
            AudioSource source = sourceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.ignoreListenerPause = true;
            return source;
        }

        private void OnEnable()
        {
            if (!configured) return;
            if (audioRoot != null) audioRoot.SetActive(true);
            if (onlineMode) return;
            Subscribe();
            SynchronizePlayers();
            RefreshImpactSubscriptions();
        }

        private void Subscribe()
        {
            if (subscribed || onlineMode) return;
            race.CountdownChanged += OnCountdownChanged;
            race.RacerProgressChanged += OnRacerProgress;
            race.RaceCompleted += OnRaceCompleted;
            race.RaceStateChanged += OnRaceStateChanged;
            vehicles.PlayerJoined += OnPlayerJoined;
            vehicles.PlayerLeft += OnPlayerLeft;
            vehicles.HandlingModelChanged += OnSelectionChanged;
            vehicles.VehicleFamilyChanged += OnSelectionChanged;
            vehicles.ControllerConnectionChanged += OnConnectionChanged;
            if (weapons != null)
            {
                weapons.PickupPresentationAcquired += OnPickupAcquired;
                weapons.WeaponPresentationSpawned += OnWeaponSpawned;
                weapons.WeaponPresentationResolved += OnWeaponResolved;
                weapons.CombatCleared += OnCombatCleared;
            }
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (race != null)
            {
                race.CountdownChanged -= OnCountdownChanged;
                race.RacerProgressChanged -= OnRacerProgress;
                race.RaceCompleted -= OnRaceCompleted;
                race.RaceStateChanged -= OnRaceStateChanged;
            }
            if (vehicles != null)
            {
                vehicles.PlayerJoined -= OnPlayerJoined;
                vehicles.PlayerLeft -= OnPlayerLeft;
                vehicles.HandlingModelChanged -= OnSelectionChanged;
                vehicles.VehicleFamilyChanged -= OnSelectionChanged;
                vehicles.ControllerConnectionChanged -= OnConnectionChanged;
            }
            if (weapons != null)
            {
                weapons.PickupPresentationAcquired -= OnPickupAcquired;
                weapons.WeaponPresentationSpawned -= OnWeaponSpawned;
                weapons.WeaponPresentationResolved -= OnWeaponResolved;
                weapons.CombatCleared -= OnCombatCleared;
            }
            subscribed = false;
        }

        private void SynchronizePlayers()
        {
            for (int slot = 0; slot < enginePlayers.Length; slot++)
            {
                LocalPlayer found = null;
                for (int i = 0; i < vehicles.Players.Count; i++)
                    if (vehicles.Players[i].PlayerIndex == slot) found = vehicles.Players[i];
                if (!ReferenceEquals(found, enginePlayers[slot]))
                {
                    ReleasePlayer(slot);
                    if (found != null) BindPlayer(found);
                }
            }
            RefreshCounts();
        }

        private void OnPlayerJoined(LocalPlayer player)
        {
            BindPlayer(player);
            RefreshCounts();
            TryPlayCue(AudioCueId.UiConfirm);
        }

        private void BindPlayer(LocalPlayer player)
        {
            int slot = player?.PlayerIndex ?? -1;
            if (slot < 0 || slot >= enginePlayers.Length || ReferenceEquals(enginePlayers[slot], player)) return;
            ReleasePlayer(slot);
            enginePlayers[slot] = player;
            if (player.Vehicle != null)
            {
                VehicleImpactAudioEmitter emitter = player.Vehicle.GetComponent<VehicleImpactAudioEmitter>();
                ownsImpactEmitter[slot] = emitter == null;
                if (emitter == null)
                {
                    emitter = player.Vehicle.gameObject.AddComponent<VehicleImpactAudioEmitter>();
                    emitter.Configure(slot, minimumImpactImpulse);
                }
                emitter.ImpactObserved += OnVehicleImpact;
                impactEmitters[slot] = emitter;
                scrapeCallbacks[slot] = (_, _) => TryPlayPlayerCue(AudioCueId.WallScrape, slot);
                player.Vehicle.WallGrindObserved += scrapeCallbacks[slot];
            }
            landingCallbacks[slot] = (_, strength) => TryPlayPlayerCue(AudioCueId.Landing, slot, .4f + .6f * strength);
            if (player.PresentationResponse != null) player.PresentationResponse.Landed += landingCallbacks[slot];
            recoveryCallbacks[slot] = payload => OnRecovered(slot, payload);
            if (player.Recovery != null) player.Recovery.RecoveredAt += recoveryCallbacks[slot];
            AudioSource engine = engineSources[slot];
            if (audioAvailable && engine != null && engine.clip != null && !engine.isPlaying) engine.Play();
        }

        private void OnPlayerLeft(int playerIndex)
        {
            ReleasePlayer(playerIndex);
            RefreshCounts();
        }

        private void ReleasePlayer(int slot)
        {
            if (slot < 0 || slot >= enginePlayers.Length) return;
            VehicleImpactAudioEmitter emitter = impactEmitters[slot];
            if (emitter != null)
            {
                emitter.ImpactObserved -= OnVehicleImpact;
                if (ownsImpactEmitter[slot])
                {
                    if (Application.isPlaying) Destroy(emitter);
                    else DestroyImmediate(emitter);
                }
            }
            impactEmitters[slot] = null;
            if (enginePlayers[slot]?.Recovery != null && recoveryCallbacks[slot] != null)
                enginePlayers[slot].Recovery.RecoveredAt -= recoveryCallbacks[slot];
            recoveryCallbacks[slot] = null;
            if (enginePlayers[slot]?.PresentationResponse != null)
                enginePlayers[slot].PresentationResponse.Landed -= landingCallbacks[slot];
            if (enginePlayers[slot]?.Vehicle != null)
                enginePlayers[slot].Vehicle.WallGrindObserved -= scrapeCallbacks[slot];
            landingCallbacks[slot] = null;
            scrapeCallbacks[slot] = null;
            ClearRecipient(slot);
            for (int i = 0; i < (int)AudioCueId.Count; i++)
            {
                nextCueAt[i, slot] = 0f;
                cueSequences[i, slot] = 0;
            }
            ownsImpactEmitter[slot] = false;
            enginePlayers[slot] = null;
            nextImpactAt[slot] = 0f;
            AudioSource source = engineSources[slot];
            if (source != null)
            {
                source.Stop();
                source.volume = 0f;
            }
        }

        private void RefreshCounts()
        {
            int players = 0;
            int emitters = 0;
            for (int i = 0; i < enginePlayers.Length; i++)
            {
                if (enginePlayers[i] != null) players++;
                if (impactEmitters[i] != null) emitters++;
            }
            ActiveEngineVoiceCount = players;
            ImpactEmitterCount = emitters;
        }

        private void RefreshImpactSubscriptions()
        {
            for (int i = 0; i < impactEmitters.Length; i++)
            {
                VehicleImpactAudioEmitter emitter = impactEmitters[i];
                if (emitter == null) continue;
                emitter.ImpactObserved -= OnVehicleImpact;
                emitter.ImpactObserved += OnVehicleImpact;
            }
            for (int i = 0; i < enginePlayers.Length; i++)
            {
                if (enginePlayers[i]?.Recovery == null || recoveryCallbacks[i] == null) continue;
                enginePlayers[i].Recovery.RecoveredAt -= recoveryCallbacks[i];
                enginePlayers[i].Recovery.RecoveredAt += recoveryCallbacks[i];
            }
        }

        private void Update()
        {
            if (!audioAvailable) return;
            bool paused = IsPaused;
            if (paused && !wasPaused) ClearTransientAudio();
            wasPaused = paused;
            float now = Time.unscaledTime;
            RefreshOneShotMix(now);
            if (onlineMode)
            {
                UpdateMusic(onlineSoundState, onlineFinalLap, paused);
                UpdateOnlineEngines(paused);
                if (!paused && now >= nextAmbienceAt)
                {
                    TryPlayCue(ambienceCue);
                    nextAmbienceAt = now + 9f + (ambienceSequence++ % 5);
                }
                return;
            }
            bool finalLap = false;
            float mixScale = RcAudioMixPolicy.PlayerScale(ActiveEngineVoiceCount);
            float response = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
            for (int i = 0; i < enginePlayers.Length; i++)
            {
                LocalPlayer player = enginePlayers[i];
                AudioSource source = engineSources[i];
                if (player == null || player.Vehicle == null || source == null) continue;
                finalLap |= race.RaceRunning && race.RaceFormat == TrackRaceFormat.Circuit &&
                    race.TotalLaps > 1 && player.Racer.CurrentLap == race.TotalLaps && !player.Racer.IsFinished;
                VehicleController vehicle = player.Vehicle;
                float load = Mathf.Abs(vehicle.ThrottleInput) * (vehicle.GroundedWheelCount > 0 ? 1f : .65f);
                float driverGain = player.IsConnected && !player.Racer.IsFinished ? 1f : .25f;
                UpdateMotor(source, vehicle.CurrentSpeed, vehicle.EngineRpm, load, vehicle.BrakeInput,
                    player.FamilyVisual?.FamilyId ?? VehicleFamilyId.Touring, driverGain * mixScale, response, paused);
                UpdateTires(i, player, now);
            }
            UpdateMusic(race.CurrentState, finalLap, paused && race.CurrentState != RaceManager.RaceState.Finished);
            if (!paused && ActiveEngineVoiceCount > 0 && now >= nextAmbienceAt &&
                (race.CurrentState == RaceManager.RaceState.Idle || race.RaceRunning))
            {
                TryPlayCue(ambienceCue);
                // Leave headroom for driving cues and reuse the one-shot pool.
                nextAmbienceAt = now + 9f + (ambienceSequence++ % 5);
            }
        }

        private void UpdateMusic(RaceManager.RaceState state, bool finalLap, bool paused)
        {
            if (musicSource == null && synthesizeMusic && masterControl > 0f && musicControl > 0f)
            {
                synthesizeMusic = false;
                try { musicClip = ClubMusicScore.Create(); }
                catch (Exception error) { Debug.LogWarning($"[Audio] Club music is unavailable: {error.Message}", this); }
                if (musicClip != null)
                {
                    musicSource = CreateSource("Club Music", true);
                    musicSource.clip = musicClip;
                    musicSource.priority = 192;
                    musicSource.volume = 0f;
                }
            }
            if (musicSource == null) return;
            if (masterControl <= 0f || musicControl <= 0f)
            {
                if (musicSource.isPlaying) musicSource.Stop();
                musicSource.volume = 0f;
                return;
            }

            float level = state switch
            {
                RaceManager.RaceState.Countdown => .05f,
                RaceManager.RaceState.Racing => finalLap ? .43f : .32f,
                RaceManager.RaceState.Finished => .34f,
                _ => .28f
            };
            float pitch = state == RaceManager.RaceState.Racing ? (finalLap ? 1.045f : 1f) : .96f;
            float response = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
            float targetVolume = (paused ? .08f : level) * masterVolume * masterControl * musicControl * CurrentDuckScale;
            musicSource.volume = Mathf.Lerp(musicSource.volume, targetVolume, response);
            musicSource.pitch = Mathf.Lerp(musicSource.pitch, pitch, response);
            if (!musicSource.isPlaying) musicSource.Play();
        }

        private void UpdateOnlineEngines(bool paused)
        {
            float response = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
            float mixScale = RcAudioMixPolicy.PlayerScale(onlineLocalCount);
            for (int i = 0; i < engineSources.Length; i++)
            {
                AudioSource source = engineSources[i];
                if (source == null) continue;
                if (i >= onlineLocalCount || paused)
                {
                    source.volume = 0f;
                    continue;
                }
                UpdateMotor(source, onlineSpeedKph[i], onlineEngineRpm[i], 0f, 0f, onlineFamilies[i],
                    mixScale, response, paused);
            }
        }

        private void UpdateMotor(AudioSource source, float speedKph, float engineRpm, float load, float brake,
            VehicleFamilyId family, float mixScale, float response, bool paused)
        {
            float speed = Mathf.Clamp01(speedKph / referenceTopSpeedKph);
            float rpm = engineRpm > 0f
                ? Mathf.InverseLerp(ArcadeEngineTachometer.IdleRpm, ArcadeEngineTachometer.RedlineRpm, engineRpm)
                : speed;
            float pitchTrim = family switch
            {
                VehicleFamilyId.Buggy => 1.12f,
                VehicleFamilyId.RcTruck => .83f,
                VehicleFamilyId.Drift => 1.04f,
                _ => 1f
            };
            float pitch = (.68f + rpm * 1.05f + speed * .43f + load * .17f - brake * .11f) * pitchTrim;
            float volume = masterVolume * masterControl * effectsControl * engineVolume * mixScale * CurrentDuckScale *
                (.14f + .29f * rpm + .24f * speed + .29f * load + .08f * brake);
            source.volume = paused ? 0f : Mathf.Lerp(source.volume, volume, response);
            source.pitch = Mathf.Lerp(source.pitch, pitch, response);
            if (!source.isPlaying && source.clip != null) source.Play();
        }

        private void OnRacerProgress(RacerState racer)
        {
            if (race.RaceFormat == TrackRaceFormat.Circuit && race.TotalLaps > 1 && race.RaceRunning &&
                !racer.IsFinished && racer.CurrentLap == race.TotalLaps && racer.NextCheckpointIndex == 0)
                TryPlayPlayerCue(AudioCueId.FinalLap, racer.PlayerIndex);
        }

        private void OnCountdownChanged(int number)
        {
            if (number > 0) TryPlayCue(AudioCueId.Countdown);
            else if (number == 0) TryPlayCue(AudioCueId.Go);
        }

        private void OnRaceCompleted(System.Collections.Generic.IReadOnlyList<RacerState> standings)
        {
            // Results intentionally freeze gameplay time before RaceCompleted is published. Clear the racing mix,
            // mark the pause edge as handled, then allow only this unscaled session cue to survive in results.
            ClearTransientAudio();
            wasPaused = true;
            TryPlayRoutedCue(AudioCueId.Finish, -1, 1f, 1f, true);
        }

        private bool IsPaused => (!onlineMode && presentation != null && presentation.IsPaused) || Time.timeScale <= 0f;

        private bool OwnsConnectedPlayer(int slot) => slot >= 0 && slot < enginePlayers.Length &&
            (onlineMode ? slot < onlineLocalCount : enginePlayers[slot] != null && enginePlayers[slot].IsConnected);

        private void OnSelectionChanged(LocalPlayer player) =>
            TryPlayPlayerCue(AudioCueId.UiConfirm, player.PlayerIndex);

        private void OnPickupAcquired(PickupAcquiredPresentationPayload payload)
        {
            if (race.RaceRunning) TryPlayPlayerCue(AudioCueId.Pickup, payload.CollectorPlayerIndex);
        }

        private void OnWeaponSpawned(WeaponSpawnedPresentationPayload payload)
        {
            if (race.RaceRunning) TryPlayPlayerCue(RcAudioCueData.WeaponLaunch(payload.Kind), payload.SourcePlayerIndex);
        }

        private void OnWeaponResolved(WeaponResolvedPresentationPayload payload)
        {
            if (race.RaceRunning && (payload.AcceptedHit || payload.Kind is WeaponKind.Bolt or WeaponKind.Spinner))
                TryPlayPlayerCue(RcAudioCueData.WeaponContact(payload.Kind),
                    payload.TargetPlayerIndex >= 0 ? payload.TargetPlayerIndex : payload.SourcePlayerIndex);
        }

        private void OnRecovered(int slot, RecoveryPresentationPayload payload)
        {
            ClearRecipient(slot);
            if (race.RaceRunning) TryPlayPlayerCue(AudioCueId.Recovery, slot);
        }

        private void OnConnectionChanged(LocalPlayer player)
        {
            if (!player.IsConnected) ClearRecipient(player.PlayerIndex);
        }

        private void OnRaceStateChanged(RaceManager.RaceState state)
        {
            if (state != RaceManager.RaceState.Racing) ClearTransientAudio();
            nextAmbienceAt = Time.unscaledTime + 9f;
        }

        private void OnCombatCleared()
        {
            for (int i = 0; i < enginePlayers.Length; i++) ClearRecipient(i);
        }

        private void OnVehicleImpact(VehicleImpactPayload payload)
        {
            if (!race.RaceRunning || IsPaused || !OwnsConnectedPlayer(payload.PlayerIndex)) return;
            Collider other = payload.OtherCollider;
            LayerMask drivableMask = surfaceMask ?? (LayerMask)(1 << PrototypeCircuitBuilder.DrivableLayer);
            // A ramp seam can produce a side-facing contact even though it belongs to the road.
            if (other != null && other.attachedRigidbody == null &&
                ((drivableMask.value & (1 << other.gameObject.layer)) != 0 ||
                 (payload.Normal.y >= .5f && TrackSurfaceMarker.TryResolve(other, out _)))) return;

            if (!TryPlayImpactFeedback(payload.PlayerIndex, payload.Impulse)) return;
            // Body contact and explicit material texture are separate bounded voices. Unknown surfaces retain
            // the body cue only; vehicle contact is explicit and never masquerades as a track material.
            if (other != null && other.GetComponentInParent<VehicleController>() != null) return;
            if (TrackSurfaceMarker.TryResolve(other, out TrackSurfaceKind surface) &&
                RcAudioCueData.TrySurfaceCue(surface, out AudioCueId cue))
                TryPlayPlayerCue(cue, payload.PlayerIndex, .65f);
            else SurfaceClassificationMissCount++;
        }

        private void UpdateTires(int slot, LocalPlayer player, float now)
        {
            VehicleController vehicle = player.Vehicle;
            if (IsPaused || !race.RaceRunning || !player.IsConnected || player.Racer.IsFinished ||
                !vehicle.isActiveAndEnabled || vehicle.GroundedWheelCount == 0 || vehicle.CurrentSpeed < 2f)
            {
                if (skidding[slot] && !IsPaused && race.RaceRunning && player.IsConnected &&
                    !player.Racer.IsFinished && vehicle.GroundedWheelCount > 0)
                    TryPlayPlayerCue(AudioCueId.SkidEnd, slot);
                skidding[slot] = false;
                return;
            }
            if (now < nextSurfaceAt[slot]) return;
            nextSurfaceAt[slot] = now + .32f + slot * .015f;
            bool drift = vehicle.HasTireScrub;
            float speed = Mathf.Clamp01(vehicle.CurrentSpeed / referenceTopSpeedKph);
            if (drift != skidding[slot])
                TryPlayPlayerCue(drift ? AudioCueId.SkidStart : AudioCueId.SkidEnd, slot);
            skidding[slot] = drift;
            bool hasContact = vehicle.TryGetRearTireContact(out WheelHit contact);
            if ((hasContact && TrackSurfaceMarker.TryResolve(contact.collider, out TrackSurfaceKind surface) &&
                RcAudioCueData.TrySurfaceCue(surface, out AudioCueId tireCue)) ||
                TryFindSurface(vehicle, out tireCue))
                TryPlayPlayerCue(tireCue, slot, .4f + speed * .6f);
            else SurfaceClassificationMissCount++;
            if (drift && hasContact)
            {
                float slip = Mathf.Max(Mathf.Abs(contact.sidewaysSlip), Mathf.Abs(contact.forwardSlip));
                TryPlayPlayerCue(AudioCueId.SkidScrub, slot, (.21f + .79f * Mathf.InverseLerp(.1f, .85f, slip)) *
                    (.5f + .5f * speed), vehicle.IsDrifting ? 1f : .84f);
            }
        }

        private bool TryFindSurface(VehicleController vehicle, out AudioCueId cue)
        {
            cue = AudioCueId.Count;
            int count = Physics.RaycastNonAlloc(vehicle.transform.position + Vector3.up * .5f, Vector3.down,
                surfaceHits, 2.5f, surfaceMask ?? (LayerMask)~0, QueryTriggerInteraction.Ignore);
            if (count == surfaceHits.Length) return false;
            Collider support = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = surfaceHits[i];
                if (hit.collider == null || hit.collider.GetComponentInParent<VehicleController>() != null ||
                    hit.normal.y < .5f || hit.distance >= nearest) continue;
                nearest = hit.distance;
                support = hit.collider;
            }
            return TrackSurfaceMarker.TryResolve(support, out TrackSurfaceKind surface) &&
                RcAudioCueData.TrySurfaceCue(surface, out cue);
        }

        /// <summary>Bounded presentation seam used by collision and combat adapters.</summary>
        public bool TryPlayImpactFeedback(int playerIndex, float impulse)
        {
            if (!OwnsConnectedPlayer(playerIndex) || IsPaused || float.IsNaN(impulse) ||
                float.IsInfinity(impulse) || impulse < minimumImpactImpulse)
                return false;
            float now = Time.unscaledTime;
            if (now < nextImpactAt[playerIndex])
            {
                DroppedCueCount++;
                RequestedCueCount++;
                CooldownDroppedCueCount++;
                return false;
            }
            float intensity = Mathf.Clamp01(impulse / Mathf.Max(.01f, fullImpactImpulse));
            AudioCueId cue = impulse >= fullImpactImpulse ? AudioCueId.HeavyImpact : AudioCueId.Impact;
            if (!TryPlayPlayerCue(cue, playerIndex, Mathf.Lerp(.35f, 1f, intensity),
                    Mathf.Lerp(.82f, 1.12f, intensity)))
                return false;
            nextImpactAt[playerIndex] = now + impactCooldown;
            return true;
        }

        /// <summary>Legacy session-cue seam. One-shot capacity stays six; important cues steal only lower tiers.</summary>
        public bool TryPlayCue(AudioCueId cue, float volumeScale = 1f, float pitch = 1f)
            => TryPlayRoutedCue(cue, -1, volumeScale, pitch);

        public bool TryPlayPlayerCue(AudioCueId cue, int playerIndex, float volumeScale = 1f, float pitch = 1f)
        {
            if (!OwnsConnectedPlayer(playerIndex)) return false;
            return TryPlayRoutedCue(cue, playerIndex, volumeScale, pitch);
        }

        private bool TryPlayRoutedCue(AudioCueId cue, int recipient, float volumeScale, float pitch,
            bool allowWhilePaused = false)
        {
            int cueIndex = (int)cue;
            if (cueIndex <= (int)AudioCueId.Engine || cueIndex >= (int)AudioCueId.Count ||
                float.IsNaN(volumeScale) || float.IsInfinity(volumeScale) || float.IsNaN(pitch) ||
                float.IsInfinity(pitch))
                return false;
            RequestedCueCount++;
            if (!isActiveAndEnabled || !audioAvailable || (IsPaused && !allowWhilePaused))
            {
                SuppressedCueCount++;
                return false;
            }
            AudioClip clip = bank.Get(cue);
            if (clip == null) { SuppressedCueCount++; return false; }
            float now = Time.unscaledTime;
            int recipientSlot = recipient >= 0 ? recipient : MaximumEngineVoices;
            AudioCueDefinition data = RcAudioCueData.Get(cue);
            bool ambience = cue == AudioCueId.ClubAmbience || data.Recipe == AudioRecipe.Ambience;
            if (masterControl <= 0f || (ambience ? ambienceControl : effectsControl) <= 0f)
            {
                SuppressedCueCount++;
                return false;
            }
            if (now < nextCueAt[cueIndex, recipientSlot])
            {
                DroppedCueCount++;
                CooldownDroppedCueCount++;
                return false;
            }
            int selectedVoice = RcAudioMixPolicy.SelectVoice(now, data.Priority, oneShotBusyUntil,
                oneShotStartedAt, oneShotPriorities, out bool stolen);
            if (selectedVoice >= 0)
            {
                AudioSource source = oneShotSources[selectedVoice];
                RcAudioCueData.Variation(cue, recipient, cueSequences[cueIndex, recipientSlot]++,
                    out float variedPitch, out float variedGain);
                source.Stop();
                source.clip = clip;
                source.pitch = Mathf.Clamp(pitch * variedPitch, .25f, 3f);
                source.priority = 128 - data.Priority * 24;
                oneShotGains[selectedVoice] = Mathf.Clamp01(volumeScale) * variedGain;
                oneShotAmbience[selectedVoice] = ambience;
                oneShotPriorities[selectedVoice] = data.Priority;
                oneShotRecipients[selectedVoice] = recipient;
                oneShotStartedAt[selectedVoice] = now;
                oneShotBusyUntil[selectedVoice] = now + clip.length / Mathf.Abs(source.pitch);
                nextCueAt[cueIndex, recipientSlot] = now + data.Cooldown;
                RefreshOneShotMix(now);
                source.Play();
                LastCue = cue;
                LastCuePlayerIndex = recipient;
                AcceptedCueCount++;
                if (stolen) StolenCueCount++;
                return true;
            }
            DroppedCueCount++;
            CapacityDroppedCueCount++;
            return false;
        }

        private void RefreshOneShotMix(float now)
        {
            int active = 0;
            int priority = 0;
            for (int i = 0; i < oneShotSources.Length; i++)
                if (now < oneShotBusyUntil[i])
                {
                    active++;
                    priority = Mathf.Max(priority, oneShotPriorities[i]);
                }
            OneShotHighWaterCount = Mathf.Max(OneShotHighWaterCount, active);
            CurrentDuckScale = RcAudioMixPolicy.DuckScale(priority);
            for (int i = 0; i < oneShotSources.Length; i++)
            {
                if (oneShotSources[i] == null) continue;
                float scale = oneShotPriorities[i] >= 3 ? 1f :
                    RcAudioMixPolicy.PlayerScale(ActiveEngineVoiceCount) * CurrentDuckScale;
                float bus = oneShotAmbience[i] ? ambienceControl : effectsControl;
                oneShotSources[i].volume = masterVolume * masterControl * cueVolume * bus * oneShotGains[i] * scale;
            }
        }

        public int GetActiveRecipientVoiceCount(int playerIndex)
        {
            int count = 0;
            for (int i = 0; i < oneShotSources.Length; i++)
                if (Time.unscaledTime < oneShotBusyUntil[i] && oneShotRecipients[i] == playerIndex) count++;
            return count;
        }

        private void ClearRecipient(int slot)
        {
            if (slot < 0 || slot >= enginePlayers.Length) return;
            for (int i = 0; i < oneShotSources.Length; i++)
                if (oneShotRecipients[i] == slot) ClearVoice(i);
            skidding[slot] = false;
            nextSurfaceAt[slot] = 0f;
            nextImpactAt[slot] = 0f;
            Array.Clear(surfaceHits, 0, surfaceHits.Length);
        }

        private void ClearVoice(int voice)
        {
            if (oneShotSources[voice] != null)
            {
                oneShotSources[voice].Stop();
                oneShotSources[voice].clip = null;
                oneShotSources[voice].volume = 0f;
            }
            oneShotBusyUntil[voice] = 0f;
            oneShotStartedAt[voice] = 0f;
            oneShotPriorities[voice] = 0;
            oneShotRecipients[voice] = -1;
            oneShotGains[voice] = 0f;
        }

        private void ClearTransientAudio()
        {
            for (int i = 0; i < oneShotSources.Length; i++) ClearVoice(i);
            for (int i = 0; i < enginePlayers.Length; i++) ClearRecipient(i);
            Array.Clear(nextCueAt, 0, nextCueAt.Length);
            CurrentDuckScale = 1f;
        }

        private void OnDisable()
        {
            Unsubscribe();
            for (int i = 0; i < impactEmitters.Length; i++)
            {
                if (impactEmitters[i] != null) impactEmitters[i].ImpactObserved -= OnVehicleImpact;
                if (enginePlayers[i]?.Recovery != null && recoveryCallbacks[i] != null)
                    enginePlayers[i].Recovery.RecoveredAt -= recoveryCallbacks[i];
            }
            ClearTransientAudio();
            for (int i = 0; i < engineSources.Length; i++)
                if (engineSources[i] != null) engineSources[i].Stop();
            if (musicSource != null) musicSource.Stop();
            if (audioRoot != null) audioRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            for (int i = 0; i < enginePlayers.Length; i++) ReleasePlayer(i);
            RefreshCounts();
            audioAvailable = false;
            bank?.Dispose();
            bank = null;
            if (musicClip != null)
            {
                if (Application.isPlaying) Destroy(musicClip); else DestroyImmediate(musicClip);
                musicClip = null;
            }
            ReleaseSourceRoot();
        }

        private void ReleaseSourceRoot()
        {
            if (audioRoot != null)
            {
                audioRoot.SetActive(false);
                if (Application.isPlaying) Destroy(audioRoot);
                else DestroyImmediate(audioRoot);
            }
            audioRoot = null;
            for (int i = 0; i < oneShotSources.Length; i++) oneShotSources[i] = null;
            for (int i = 0; i < engineSources.Length; i++) engineSources[i] = null;
        }
    }
}
