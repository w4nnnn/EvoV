using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Typed wrappers around GTA V Enhanced (Gen9) native hashes verified against natives_gen9.json and SHVDNE.
    /// </summary>
    public static partial class EvoVNatives
    {
        private const ulong HashSetPedHeadBlendData = 0x9414E18B9434C2FEUL;
        private const ulong HashSetPedMicroMorph = 0x71A5C1DBA060049EUL;
        private const ulong HashSetPedHairTint = 0x4CFFC65454C93A49UL;
        private const ulong HashSetHeadBlendEyeColor = 0x50B56988B170AFDFUL;
        private const ulong HashSetPedHeadOverlay = 0x48F44967FA05CC1EUL;
        private const ulong HashSetPedHeadOverlayTint = 0x497BF74A7B9CB952UL;
        private const ulong HashSetPedComponentVariation = 0x262B14F48D29DE80UL;
        private const ulong HashSetPedDefaultComponentVariation = 0x45EEE61580806D63UL;
        private const ulong HashSetPedPropIndex = 0x93376B65A266EB5FUL;
        private const ulong HashClearPedProp = 0x0943E5B8E078E76EUL;
        private const ulong HashIsPedComponentVariationValid = 0xE825F6B6CEA7671DUL;

        private const ulong HashGetNumberOfPedDrawableVariations = 0x27561561732A7842UL;
        private const ulong HashGetNumberOfPedTextureVariations = 0x8F7156A3142A6BADUL;
        private const ulong HashGetNumberOfPedPropDrawableVariations = 0x5FAF9754E789FB47UL;
        private const ulong HashGetNumberOfPedPropTextureVariations = 0xA6E7F1CEB523E171UL;
        private const ulong HashGetNumPedHairTints = 0xE5C0CF872C2AD150UL;
        private const ulong HashGetNumPedMakeupTints = 0xD1F7CA1535D22818UL;
        private const ulong HashGetPedHairTintColor = 0x4852FC386E2E1BB5UL;
        private const ulong HashGetPedMakeupTintColor = 0x013E5CFC38CD5387UL;
        private const ulong HashGetPedHeadOverlayNum = 0xCF1CE768BB43480EUL;





        public static void SetPedHeadBlendData(
            int pedHandle,
            int shapeFirstId,
            int shapeSecondId,
            int shapeThirdId,
            int skinFirstId,
            int skinSecondId,
            int skinThirdId,
            float shapeMix,
            float skinMix,
            float thirdMix,
            bool isParent = false)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call(
                (Hash)HashSetPedHeadBlendData,
                pedHandle,
                shapeFirstId,
                shapeSecondId,
                shapeThirdId,
                skinFirstId,
                skinSecondId,
                skinThirdId,
                shapeMix,
                skinMix,
                thirdMix,
                isParent);
        }

        public static void SetPedMicroMorph(int pedHandle, int index, float scale)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedMicroMorph, pedHandle, index, scale);
        }

        public static void SetPedHairTint(int pedHandle, int colorId, int highlightColorId)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedHairTint, pedHandle, colorId, highlightColorId);
        }

        public static void SetHeadBlendEyeColor(int pedHandle, int index)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetHeadBlendEyeColor, pedHandle, index);
        }

        public static void SetPedHeadOverlay(int pedHandle, int overlayId, int index, float opacity)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedHeadOverlay, pedHandle, overlayId, index, opacity);
        }

        public static void SetPedHeadOverlayTint(
            int pedHandle,
            int overlayId,
            int colorType,
            int colorId,
            int secondColorId)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedHeadOverlayTint, pedHandle, overlayId, colorType, colorId, secondColorId);
        }

        public static void SetPedComponentVariation(
            int pedHandle,
            int componentId,
            int drawableId,
            int textureId,
            int paletteId = 0)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedComponentVariation, pedHandle, componentId, drawableId, textureId, paletteId);
        }

        public static void SetPedDefaultComponentVariation(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedDefaultComponentVariation, pedHandle);
        }

        public static void SetPedPropIndex(
            int pedHandle,
            int propId,
            int drawableId,
            int textureId,
            bool attach = true)
        {
            if (pedHandle == 0)
            {
                return;
            }

            // natives_gen9.json defines a 6th trailing Any p5 (unused in SHVDNE PedProp.cs; pass 0 cleanly).
            Function.Call((Hash)HashSetPedPropIndex, pedHandle, propId, drawableId, textureId, attach, 0);
        }

        public static void ClearPedProp(int pedHandle, int propId)
        {
            if (pedHandle == 0)
            {
                return;
            }

            // natives_gen9.json defines a 3rd trailing Any p2 (unused in SHVDNE PedProp.cs; pass 0 cleanly).
            Function.Call((Hash)HashClearPedProp, pedHandle, propId, 0);
        }

        public static bool IsPedComponentVariationValid(int pedHandle, int componentId, int drawableId, int textureId)
        {
            if (pedHandle == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsPedComponentVariationValid, pedHandle, componentId, drawableId, textureId);
        }

        public static int GetNumDrawableVariations(int pedHandle, int componentId)
        {
            if (pedHandle == 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedDrawableVariations, pedHandle, componentId));
        }

        public static int GetNumTextureVariations(int pedHandle, int componentId, int drawableId)
        {
            if (pedHandle == 0 || drawableId < 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedTextureVariations, pedHandle, componentId, drawableId));
        }

        public static int GetNumPropDrawableVariations(int pedHandle, int propId)
        {
            if (pedHandle == 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedPropDrawableVariations, pedHandle, propId));
        }

        public static int GetNumPropTextureVariations(int pedHandle, int propId, int drawableId)
        {
            if (pedHandle == 0 || drawableId < 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedPropTextureVariations, pedHandle, propId, drawableId));
        }

        public static int GetNumHairTints()
        {
            return Math.Max(0, Function.Call<int>((Hash)HashGetNumPedHairTints));
        }

        public static int GetNumMakeupTints()
        {
            return Math.Max(0, Function.Call<int>((Hash)HashGetNumPedMakeupTints));
        }

        public static void GetPedHairTintColor(int hairColorIndex, out int r, out int g, out int b)
        {
            using (var outR = new OutputArgument())
            using (var outG = new OutputArgument())
            using (var outB = new OutputArgument())
            {
                Function.Call((Hash)HashGetPedHairTintColor, hairColorIndex, outR, outG, outB);
                r = ClampByte(outR.GetResult<int>());
                g = ClampByte(outG.GetResult<int>());
                b = ClampByte(outB.GetResult<int>());
            }
        }

        public static void GetPedMakeupTintColor(int makeupColorIndex, out int r, out int g, out int b)
        {
            using (var outR = new OutputArgument())
            using (var outG = new OutputArgument())
            using (var outB = new OutputArgument())
            {
                Function.Call((Hash)HashGetPedMakeupTintColor, makeupColorIndex, outR, outG, outB);
                r = ClampByte(outR.GetResult<int>());
                g = ClampByte(outG.GetResult<int>());
                b = ClampByte(outB.GetResult<int>());
            }
        }

        private static int ClampByte(int value)
        {
            return value < 0 ? 0 : (value > 255 ? 255 : value);
        }

        public static int GetHeadOverlayNum(int overlayId)
        {
            if (overlayId < 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetPedHeadOverlayNum, overlayId));
        }

        private const ulong HashGetScreenCoordFromWorldCoord = 0x34E82F05DF2974F5UL;

        /// <summary>
        /// Projects a 3D world position to normalized 2D screen coordinates [0..1].
        /// Returns false if the point is behind the camera or outside the viewport.
        /// </summary>
        public static bool TryWorld3DToScreen2D(
            float worldX,
            float worldY,
            float worldZ,
            out float screenX,
            out float screenY)
        {
            screenX = 0f;
            screenY = 0f;
            using (var outX = new OutputArgument())
            using (var outY = new OutputArgument())
            {
                bool onScreen = Function.Call<bool>(
                    (Hash)HashGetScreenCoordFromWorldCoord,
                    worldX,
                    worldY,
                    worldZ,
                    outX,
                    outY);
                if (!onScreen)
                {
                    return false;
                }

                float sx = outX.GetResult<float>();
                float sy = outY.GetResult<float>();
                if (sx < 0f || sx > 1f || sy < 0f || sy > 1f)
                {
                    return false;
                }

                screenX = sx;
                screenY = sy;
                return true;
            }
        }
    }
}
