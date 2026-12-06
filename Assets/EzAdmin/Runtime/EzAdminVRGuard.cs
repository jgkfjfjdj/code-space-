// Copyright (c) 2026 EzAdmin. All rights reserved.
// Licensed under the EzAdmin Client License. See LICENSE-CLIENT.txt.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace EzAdmin.Client
{
    [AddComponentMenu("EzAdmin/EzAdmin VR Guard")]
    public sealed class EzAdminVRGuard : MonoBehaviour
    {
        [Serializable] public class SuspicionEvent : UnityEvent<string, string> { }

        [Header("This player's rig")]
        [Tooltip("The player's head (camera or networked head).")]
        [SerializeField] private Transform _head;
        [SerializeField] private Transform _leftHand;
        [SerializeField] private Transform _rightHand;
        [Tooltip("What moves when the player moves. Leave empty to use this object.")]
        [SerializeField] private Transform _body;

        [Header("Who this is")]
        [Tooltip("Tick on the player this device controls. Leave off on other players' avatars: those are watched " +
                 "and reported by everyone who can see them. Or call SetPlayer from your network code.")]
        [SerializeField] private bool _isLocalPlayer;
        [Tooltip("The PlayFab id of the player this avatar belongs to. Needed on other players' avatars.")]
        [SerializeField] private string _playFabId = "";

        [Header("Limits")]
        [Tooltip("Furthest a hand may be from the head, in metres. A real arm reaches about 1.")]
        [SerializeField] private float _maxReach = 1.35f;
        [Tooltip("Fastest the player may move, in metres per second, held for a moment.")]
        [SerializeField] private float _maxSpeed = 14f;
        [Tooltip("A jump further than this in one check counts as a teleport. Call AllowTeleport() for your own.")]
        [SerializeField] private float _teleportDistance = 8f;
        [Tooltip("How much the player's size may drift from where it started.")]
        [SerializeField] private float _scaleTolerance = 0.15f;

        [Header("Optional checks")]
        [Tooltip("Off by default: turn on if your game has no flying, gliding or long falls.")]
        [SerializeField] private bool _checkFlying;
        [SerializeField] private float _maxAirSeconds = 6f;
        [SerializeField] private LayerMask _ground = ~0;
        [Tooltip("Layers the player must never pass through, such as your walls. Nothing selected skips it.")]
        [SerializeField] private LayerMask _walls = 0;
        [Tooltip("This device only: gravity, physics step and game speed must not change.")]
        [SerializeField] private bool _checkPhysics = true;

        [Header("How sure before reporting")]
        [Tooltip("Times a limit must be broken within the window before it is reported.")]
        [SerializeField] private int _strikesNeeded = 3;
        [SerializeField] private float _strikeWindow = 10f;

        [SerializeField] private SuspicionEvent _onSuspicious = new SuspicionEvent();

        private const float SampleEvery = 0.2f;
        private const float MaxGrace = 5f;
        private readonly Dictionary<string, List<float>> _strikes = new Dictionary<string, List<float>>();
        private readonly Dictionary<string, float> _lastReport = new Dictionary<string, float>();
        private Vector3 _lastPos;
        private Vector3 _startScale;
        private Vector3 _gravity;
        private float _fixedStep;
        private float _nextSample;
        private float _graceUntil;
        private float _airborne;
        private bool _ready;

        public bool IsLocalPlayer => _isLocalPlayer;
        public string PlayFabId => _playFabId;
        public SuspicionEvent OnSuspicious => _onSuspicious;

        public void SetPlayer(string playFabId, bool isLocalPlayer)
        {
            _playFabId = playFabId ?? "";
            _isLocalPlayer = isLocalPlayer;
            AllowTeleport();
        }

        public void SetRig(Transform head, Transform leftHand, Transform rightHand, Transform body = null)
        {
            _head = head;
            _leftHand = leftHand;
            _rightHand = rightHand;
            _body = body;
            AllowTeleport();
        }

        public void AllowTeleport(float seconds = 2f)
        {
            _graceUntil = Time.realtimeSinceStartup + Mathf.Clamp(seconds, 0f, MaxGrace);
            _ready = false;
        }

        private Transform Body => _body != null ? _body : transform;

        private void OnEnable()
        {
            _gravity = Physics.gravity;
            _fixedStep = Time.fixedDeltaTime;
            AllowTeleport(3f);
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < _nextSample) return;
            float now = Time.realtimeSinceStartup;
            float dt = SampleEvery;
            _nextSample = now + SampleEvery;

            Vector3 pos = Body.position;
            if (!_ready)
            {
                _lastPos = pos;
                _startScale = Body.lossyScale;
                _ready = now >= _graceUntil;
                return;
            }

            float moved = Vector3.Distance(pos, _lastPos);
            if (moved > _teleportDistance) Strike("vr_teleport", $"jumped {moved:0.0} m in {dt:0.0} s");
            else if (moved / dt > _maxSpeed) Strike("vr_speed", $"{moved / dt:0.0} m/s (limit {_maxSpeed:0.#})");

            if (_walls.value != 0 && moved > 0.3f && moved < _teleportDistance &&
                Physics.Linecast(_lastPos + Vector3.up * 0.5f, pos + Vector3.up * 0.5f, _walls, QueryTriggerInteraction.Ignore))
                Strike("vr_noclip", "moved through a wall");

            if (_head != null)
            {
                float scale = Mathf.Max(0.01f, Body.lossyScale.y / Mathf.Max(0.01f, _startScale.y));
                float reach = 0f;
                if (_leftHand != null) reach = Mathf.Max(reach, Vector3.Distance(_head.position, _leftHand.position));
                if (_rightHand != null) reach = Mathf.Max(reach, Vector3.Distance(_head.position, _rightHand.position));
                if (reach > _maxReach * scale) Strike("vr_reach", $"hand {reach:0.00} m from head (limit {_maxReach * scale:0.00})");
            }

            if (_startScale.y > 0.0001f && Mathf.Abs(Body.lossyScale.y / _startScale.y - 1f) > _scaleTolerance)
                Strike("vr_scale", $"size x{Body.lossyScale.y / _startScale.y:0.00}");

            if (_checkFlying)
            {
                bool grounded = Physics.Raycast(pos + Vector3.up * 0.1f, Vector3.down, 3f, _ground, QueryTriggerInteraction.Ignore);
                _airborne = grounded || pos.y < _lastPos.y - 0.05f ? 0f : _airborne + dt;
                if (_airborne > _maxAirSeconds) Strike("vr_fly", $"in the air for {_airborne:0} s");
            }

            if (_isLocalPlayer && _checkPhysics)
            {
                if ((Physics.gravity - _gravity).sqrMagnitude > 0.01f)
                    Report("physics", $"gravity changed to {Physics.gravity.y:0.00}");
                else if (Mathf.Abs(Time.fixedDeltaTime - _fixedStep) > 0.0001f)
                    Report("physics", $"physics step changed to {Time.fixedDeltaTime:0.0000}");
            }

            _lastPos = pos;
        }

        private void Strike(string check, string detail)
        {
            float now = Time.realtimeSinceStartup;
            if (!_strikes.TryGetValue(check, out var times)) _strikes[check] = times = new List<float>();
            times.Add(now);
            times.RemoveAll(t => now - t > _strikeWindow);
            if (times.Count < _strikesNeeded) return;
            times.Clear();
            Report(check, detail);
        }

        private void Report(string check, string detail)
        {
            float now = Time.realtimeSinceStartup;
            if (_lastReport.TryGetValue(check, out float last) && now - last < 60f) return;
            _lastReport[check] = now;
            _onSuspicious.Invoke(check, detail);
            if (_isLocalPlayer)
            {
                EzAdminAntiCheat.ReportCheck(check, detail);
            }
            else if (!string.IsNullOrEmpty(_playFabId) && EzAdminClient.Instance != null)
            {
                EzAdminClient.Instance.ReportPeer(_playFabId, check, detail);
            }
        }
    }
}
