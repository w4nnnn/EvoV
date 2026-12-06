using System;
using System.Diagnostics;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.UI
{
    /// <summary>
    /// Manages the temporary GTA Online Mugshot / Line-up interior room used during new character creation.
    /// </summary>
    internal sealed class CreatorStudioEnvironment
    {
        private const string ComponentName = "CreatorStudioEnv";

        private const float MugshotX = 402.89f;
        private const float MugshotY = -996.87f;
        private const float MugshotZ = -99.00f;
        private const float MugshotHeading = 180.0f;
        private const int InteriorReadyTimeoutMs = 1500;
        private const int CollisionRestoreTimeoutMs = 500;

        private readonly EvoVLogger _logger;

        private int _pinnedInterior;
        private bool _isInMugshotRoom;
        private bool _hasCapturedRestorePos;
        private float _restoreX;
        private float _restoreY;
        private float _restoreZ;
        private float _restoreHeading;

        public CreatorStudioEnvironment(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public bool IsInMugshotRoom => _isInMugshotRoom;

        public void EnterMugshotRoom(bool captureRestorePosition)
        {
            ExitStudio(restorePosition: false, allowWait: false);

            Ped ped = Game.Player?.Character;
            if (captureRestorePosition && ped != null && ped.Exists())
            {
                Vector3 pos = ped.Position;
                _restoreX = pos.X;
                _restoreY = pos.Y;
                _restoreZ = pos.Z;
                _restoreHeading = ped.Heading;
                _hasCapturedRestorePos = true;
            }

            try
            {
                int interior = EvoVNatives.GetInteriorAtCoords(MugshotX, MugshotY, MugshotZ);
                if (interior <= 0)
                {
                    _logger?.Warn(ComponentName, "Mugshot Room interior handle unavailable; falling back to in-place creator.");
                    return;
                }

                EvoVNatives.PinInteriorInMemory(interior);
                EvoVNatives.RefreshInterior(interior);
                EvoVNatives.RequestCollisionAtCoord(MugshotX, MugshotY, MugshotZ);
                EvoVNatives.LoadScene(MugshotX, MugshotY, MugshotZ);

                var sw = Stopwatch.StartNew();
                while (!EvoVNatives.IsInteriorReady(interior))
                {
                    if (sw.ElapsedMilliseconds >= InteriorReadyTimeoutMs)
                    {
                        _logger?.Warn(ComponentName, $"Mugshot Room interior {interior} timed out; falling back to in-place creator.");
                        EvoVNatives.UnpinInterior(interior);
                        return;
                    }

                    Script.Wait(50);
                }

                _pinnedInterior = interior;
                _isInMugshotRoom = true;
                EnsurePedAtStudioAnchor(Game.Player?.Character);

                _logger?.Info(ComponentName, $"Entered Mugshot Studio Room (interior={interior}).");
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed entering Mugshot Studio Room; falling back to in-place creator.", ex);
                ExitStudio(restorePosition: false, allowWait: false);
            }
        }

        public void EnsurePedAtStudioAnchor(Ped ped)
        {
            if (!_isInMugshotRoom || ped == null || !ped.Exists())
            {
                return;
            }

            ped.IsPositionFrozen = true;
            EvoVNatives.ClearPedTasksImmediately(ped.Handle);
            EvoVNatives.RequestCollisionAtCoord(MugshotX, MugshotY, MugshotZ);
            EvoVNatives.SetEntityCoordsNoOffset(ped.Handle, MugshotX, MugshotY, MugshotZ);
            EvoVNatives.SetEntityHeading(ped.Handle, MugshotHeading);
        }

        public void ExitStudio(bool restorePosition, bool allowWait)
        {
            try
            {
                Ped ped = Game.Player?.Character;
                if (ped != null && ped.Exists())
                {
                    if (restorePosition && _hasCapturedRestorePos)
                    {
                        EvoVNatives.ClearPedTasksImmediately(ped.Handle);
                        EvoVNatives.RequestCollisionAtCoord(_restoreX, _restoreY, _restoreZ);
                        EvoVNatives.SetEntityCoordsNoOffset(ped.Handle, _restoreX, _restoreY, _restoreZ);
                        EvoVNatives.SetEntityHeading(ped.Handle, _restoreHeading);

                        if (allowWait)
                        {
                            var sw = Stopwatch.StartNew();
                            while (ped.Exists() && !EvoVNatives.HasCollisionLoadedAroundEntity(ped.Handle))
                            {
                                if (sw.ElapsedMilliseconds >= CollisionRestoreTimeoutMs)
                                {
                                    break;
                                }

                                Script.Wait(50);
                            }
                        }
                    }

                    if (ped.Exists())
                    {
                        ped.IsPositionFrozen = false;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Error restoring ped position while exiting Studio.", ex);
            }
            finally
            {
                _hasCapturedRestorePos = false;
                _isInMugshotRoom = false;

                if (_pinnedInterior > 0)
                {
                    try
                    {
                        EvoVNatives.UnpinInterior(_pinnedInterior);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Error(ComponentName, $"Failed unpinning Mugshot interior {_pinnedInterior}.", ex);
                    }

                    _pinnedInterior = 0;
                }
            }
        }
    }
}
