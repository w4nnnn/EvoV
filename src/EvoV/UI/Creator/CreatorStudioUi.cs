using System;
using System.Drawing;
using EvoV.Character;
using EvoV.GameBridge;

namespace EvoV.UI
{
    /// <summary>
    /// Character Creator lifecycle and camera orbit host backed by CreatorStudioOverlay (React).
    /// </summary>
    internal sealed partial class CreatorStudioUi
    {
        private enum StudioTab
        {
            Identity = 0,
            Heritage = 1,
            Face = 2,
            Hair = 3,
            Outfit = 4
        }

        private const float PanelX = 42f;
        private const float PanelY = 36f;
        private const float PanelW = 456f;
        private const float PanelH = 1004f;

        private static readonly (int Slot, string Name, int ColorType)[] OverlayInfos =
        {
            (0, "Blemishes", 0),
            (1, "Facial Hair", 1),
            (2, "Eyebrows", 1),
            (3, "Ageing", 0),
            (4, "Makeup", 2),
            (5, "Blush", 2),
            (6, "Complexion", 0),
            (7, "Sun Damage", 0),
            (8, "Lipstick", 2),
            (9, "Moles / Freckles", 0),
            (10, "Chest Hair", 1),
            (11, "Body Blemishes", 0),
            (12, "Add Body Blemishes", 0)
        };

        private static readonly (int Id, string Label, bool IsProp)[] OutfitSlots =
        {
            (11, "Top / Jacket", false),
            (1, "Mask", false),
            (8, "Undershirt", false),
            (3, "Torso / Arms", false),
            (4, "Pants", false),
            (6, "Shoes", false),
            (7, "Accessories", false),
            (0, "Hat", true),
            (1, "Glasses", true)
        };

        private readonly CharacterCreatorMenu _host;
        private readonly CreatorCameraController _camera;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();

        private bool _isOpen;
        private bool _waitAcceptRelease;
        private StudioTab _activeTab = StudioTab.Identity;
        private bool _isGridDragging;
        private bool _isOrbitDragging;
        private float _lastDragX;
        private bool _radarHiddenByCreator;

        private Color[] _hairPalette = Array.Empty<Color>();
        private Color[] _makeupPalette = Array.Empty<Color>();

        public CreatorStudioUi(CharacterCreatorMenu host, CreatorCameraController camera)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _camera = camera ?? throw new ArgumentNullException(nameof(camera));
        }

        public bool IsOpen => _isOpen;

        public void Open()
        {
            _isOpen = true;
            _waitAcceptRelease = true;
            _activeTab = StudioTab.Identity;
            _isGridDragging = false;
            _isOrbitDragging = false;
            _ui.ResetInputState();

            RefreshColorPalettes();
            RebuildPaletteHexCache();
            EvoVNatives.DisplayRadar(false);
            _radarHiddenByCreator = true;
        }

        public void Close()
        {
            _isOpen = false;
            _waitAcceptRelease = false;
            _isGridDragging = false;
            _isOrbitDragging = false;
            _ui.ResetInputState();
            NotifyOverlayClosed();

            if (_radarHiddenByCreator)
            {
                EvoVNatives.DisplayRadar(true);
                _radarHiddenByCreator = false;
            }
        }

        public void UpdateAndDraw()
        {
            if (!_isOpen)
            {
                return;
            }

            TryUpdateReactOverlay();
        }

        private void RefreshColorPalettes()
        {
            int hairCount = Math.Max(1, _host.MaxHairTints);
            _hairPalette = new Color[hairCount];
            for (int i = 0; i < hairCount; i++)
            {
                EvoVNatives.GetPedHairTintColor(i, out int r, out int g, out int b);
                _hairPalette[i] = Color.FromArgb(255, r, g, b);
            }

            int makeupCount = Math.Max(1, _host.MaxMakeupTints);
            _makeupPalette = new Color[makeupCount];
            for (int i = 0; i < makeupCount; i++)
            {
                EvoVNatives.GetPedMakeupTintColor(i, out int r, out int g, out int b);
                _makeupPalette[i] = Color.FromArgb(255, r, g, b);
            }
        }

        private void HandleBackgroundOrbitDrag(float camBarX, float camBarY, float camBarW, float camBarH)
        {
            bool insideUi = _ui.Hit(PanelX, PanelY, PanelW, PanelH) || _ui.Hit(camBarX, camBarY, camBarW, camBarH);

            if (_ui.LeftJustPressed && !insideUi && _ui.ActiveSliderId == null && !_isGridDragging)
            {
                _isOrbitDragging = true;
                _lastDragX = _ui.Cursor.X;
            }

            if (_isOrbitDragging && _ui.LeftPressed)
            {
                float deltaX = _ui.Cursor.X - _lastDragX;
                _lastDragX = _ui.Cursor.X;
                if (Math.Abs(deltaX) > 0.05f)
                {
                    _camera.RotateYaw(deltaX * 0.35f);
                }
            }
        }

        private void SwitchTab(StudioTab next)
        {
            _activeTab = next;
            _ui.ActiveSliderId = null;
            _isGridDragging = false;

            if (next == StudioTab.Heritage || next == StudioTab.Face || next == StudioTab.Hair)
            {
                _camera.SetFocusMode(CreatorCameraFocus.Face);
            }
            else
            {
                _camera.SetFocusMode(CreatorCameraFocus.FullBody);
            }
        }

        private static void ComputeCameraBarBounds(float screenW, out float x, out float y, out float w, out float h)
        {
            float openLeft = PanelX + PanelW + 24f;
            w = 472f;
            h = 50f;
            x = Math.Max(openLeft, openLeft + (screenW - openLeft - w) * 0.5f);
            y = 986f;
        }
    }
}
