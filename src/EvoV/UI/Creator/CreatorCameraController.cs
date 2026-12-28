using System;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.UI
{
    /// <summary>
    /// Manages the scripted orbit camera and soft preview lighting used by the Character Creator.
    /// </summary>
    public sealed class CreatorCameraController
    {
        private const string ComponentName = "CreatorCamera";

        private static readonly Control[] BlockedCreatorControls =
        {
            Control.MoveUpDown,
            Control.MoveLeftRight,
            Control.Sprint,
            Control.Jump,
            Control.Attack,
            Control.Attack2,
            Control.Aim,
            Control.LookBehind,
            Control.CharacterWheel,
            Control.SelectCharacterMichael,
            Control.SelectCharacterFranklin,
            Control.SelectCharacterTrevor,
            Control.SelectCharacterMultiplayer
        };

        private readonly EvoVLogger _logger;

        private Camera _camera;
        private Ped _target;
        private bool _isOpen;
        private bool _hasSavedFrozenState;
        private bool _savedFrozenState;
        private CreatorCameraFocus _focusMode = CreatorCameraFocus.FullBody;
        private float _yawOffsetDeg;

        public CreatorCameraController(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public bool IsOpen => _isOpen;

        public CreatorCameraFocus FocusMode => _focusMode;

        public float YawOffsetDeg => _yawOffsetDeg;

        public void Open(Ped target)
        {
            Close();

            if (target == null || !target.Exists())
            {
                _logger?.Warn(ComponentName, "Cannot open creator camera because target ped does not exist.");
                return;
            }

            try
            {
                _target = target;
                _savedFrozenState = target.IsPositionFrozen;
                _hasSavedFrozenState = true;
                target.IsPositionFrozen = true;
                EvoVNatives.ClearPedTasksImmediately(target.Handle);

                _focusMode = CreatorCameraFocus.FullBody;
                _yawOffsetDeg = 0f;

                ComputeCameraVectors(target, _focusMode, _yawOffsetDeg, out Vector3 camPos, out Vector3 lookAt, out float fov);

                _camera = Camera.Create(
                    ScriptedCameraNameHash.DefaultScriptedCamera,
                    camPos,
                    Vector3.Zero,
                    fov,
                    startActivated: true);

                if (_camera == null || !_camera.Exists())
                {
                    _camera = null;
                    RestoreFrozenState();
                    _target = null;
                    _logger?.Warn(ComponentName, "Failed to allocate scripted creator camera.");
                    return;
                }

                _camera.PointAt(lookAt);
                ScriptCameraDirector.StartRendering();
                _isOpen = true;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to open creator camera.", ex);
                Close();
            }
        }

        public void SetTarget(Ped target)
        {
            if (!_isOpen)
            {
                return;
            }

            if (target == null || !target.Exists())
            {
                return;
            }

            bool isSameTarget = _target != null && _target.Exists() && _target.Handle == target.Handle;
            if (!isSameTarget)
            {
                RestoreFrozenState();
                _target = target;
                _savedFrozenState = target.IsPositionFrozen;
                _hasSavedFrozenState = true;
            }
            else
            {
                _target = target;
            }

            target.IsPositionFrozen = true;
            EvoVNatives.ClearPedTasksImmediately(target.Handle);
            UpdateCameraTransform();
        }

        public void SetFocusMode(CreatorCameraFocus focus)
        {
            _focusMode = focus;
            if (_isOpen)
            {
                UpdateCameraTransform();
            }
        }

        public void RotateYaw(float deltaDeg)
        {
            _yawOffsetDeg = CreatorCameraMath.NormalizeYawOffset(_yawOffsetDeg + deltaDeg);
            if (_isOpen)
            {
                UpdateCameraTransform();
            }
        }

        public void UpdateTick()
        {
            if (!_isOpen)
            {
                return;
            }

            for (int i = 0; i < BlockedCreatorControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(0, (int)BlockedCreatorControls[i], true);
            }

            if (_target == null || !_target.Exists())
            {
                Ped fallback = Game.Player?.Character;
                if (fallback != null && fallback.Exists())
                {
                    SetTarget(fallback);
                }
                else
                {
                    Close();
                    return;
                }
            }

            if (_camera == null || !_camera.Exists())
            {
                Close();
                return;
            }

            _target.IsPositionFrozen = true;
            UpdateCameraTransform();

            Vector3 anchor = ResolveAnchorPosition(_target, _focusMode);
            var (lx, ly, lz) = CreatorCameraMath.ComputeOrbitPosition(
                anchor.X,
                anchor.Y,
                anchor.Z,
                _target.Heading,
                _yawOffsetDeg + 20f,
                1.4f,
                0.55f);

            EvoVNatives.DrawLightWithRange(lx, ly, lz, 255, 248, 240, 6.0f, 1.8f);
        }

        public void Close()
        {
            bool wasOpenOrHadCamera = _isOpen || _camera != null;
            _isOpen = false;

            try
            {
                if (wasOpenOrHadCamera)
                {
                    ScriptCameraDirector.StopRendering();
                }

                if (_camera != null)
                {
                    if (_camera.Exists())
                    {
                        _camera.IsActive = false;
                        _camera.Delete();
                    }

                    _camera = null;
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Error while closing creator camera.", ex);
                _camera = null;
            }
            finally
            {
                RestoreFrozenState();
                _target = null;
                _hasSavedFrozenState = false;
            }
        }

        private void UpdateCameraTransform()
        {
            if (_camera == null || !_camera.Exists() || _target == null || !_target.Exists())
            {
                return;
            }

            ComputeCameraVectors(_target, _focusMode, _yawOffsetDeg, out Vector3 camPos, out Vector3 lookAt, out float fov);
            _camera.Position = camPos;
            _camera.FieldOfView = fov;
            _camera.PointAt(lookAt);
        }

        private void RestoreFrozenState()
        {
            if (!_hasSavedFrozenState || _target == null || !_target.Exists())
            {
                return;
            }

            try
            {
                _target.IsPositionFrozen = _savedFrozenState;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to restore target ped frozen state.", ex);
            }
        }

        private static void ComputeCameraVectors(
            Ped target,
            CreatorCameraFocus focus,
            float yawOffsetDeg,
            out Vector3 camPos,
            out Vector3 lookAt,
            out float fov)
        {
            CreatorFocusParameters focusParams = CreatorCameraMath.GetFocusParameters(focus);
            Vector3 anchor = ResolveAnchorPosition(target, focus);

            var (cx, cy, cz) = CreatorCameraMath.ComputeOrbitPosition(
                anchor.X,
                anchor.Y,
                anchor.Z,
                target.Heading,
                yawOffsetDeg,
                focusParams.Distance,
                focusParams.HeightOffset);

            camPos = new Vector3(cx, cy, cz);
            lookAt = new Vector3(anchor.X, anchor.Y, anchor.Z + focusParams.LookHeightOffset);
            fov = focusParams.FieldOfView;
        }

        private static Vector3 ResolveAnchorPosition(Ped target, CreatorCameraFocus focus)
        {
            if (focus == CreatorCameraFocus.Face)
            {
                PedBone headBone = target.Bones[Bone.SkelHead];
                if (headBone.Index != -1)
                {
                    return headBone.Position;
                }

                return target.Position + new Vector3(0f, 0f, 0.65f);
            }

            return target.Position;
        }
    }
}
