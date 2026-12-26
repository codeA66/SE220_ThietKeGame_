using System.Collections.Generic;
using DeadCells.HUD;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.Core.Tests
{
    public sealed class DeadCellsMinimapTests
    {
        [Test]
        public void WorldToCell_AndChunkStorage_HandleNegativeCoordinatesCleanly()
        {
            var map = new MinimapMapData(0.5f);

            Assert.AreEqual(new Vector2Int(0, 0), map.WorldToCell(new Vector2(0.1f, 0.1f)));
            Assert.AreEqual(new Vector2Int(-1, -1), map.WorldToCell(new Vector2(-0.1f, -0.1f)));
            Assert.AreEqual(new Vector2Int(-33, -17), map.WorldToCell(new Vector2(-16.1f, -8.1f)));

            map.SetCell(-1, -1, MinimapCellKind.Solid);
            map.SetCell(-17, -16, MinimapCellKind.Climbable);
            map.SetCell(16, 0, MinimapCellKind.OneWay);

            Assert.AreEqual(MinimapCellKind.Solid, map.GetCell(-1, -1));
            Assert.AreEqual(MinimapCellKind.Climbable, map.GetCell(-17, -16));
            Assert.AreEqual(MinimapCellKind.OneWay, map.GetCell(16, 0));
            Assert.AreEqual(MinimapCellKind.Empty, map.GetCell(-2, -1));
        }

        [Test]
        public void RevealAround_RefreshesAfterTerrainRadiusAndCellChanges()
        {
            var map = new MinimapMapData(1f);
            bool gateClosed = true;
            MinimapCellKind Corridor(int x, int y) =>
                y != 0 || (gateClosed && x == 1) ? MinimapCellKind.Solid : MinimapCellKind.Empty;

            var center = new Vector2(0.25f, 0.25f);
            map.RevealAround(center, 3f, 1f, Corridor);
            Assert.AreEqual(0, map.RevealAround(new Vector2(0.75f, 0.25f), 3f, 1f, Corridor));
            Assert.IsFalse(map.IsExplored(2, 0));

            gateClosed = false;
            map.InvalidateSamples(1, 0, 1, 0);
            Assert.Greater(map.RevealAround(center, 3f, 1f, Corridor), 0);
            Assert.IsTrue(map.IsExplored(2, 0));

            map.SetCell(0, 1, MinimapCellKind.Empty);
            Assert.AreEqual(1, map.RevealAround(center, 3f, 1f, Corridor));
            map.SetCell(0, 2, MinimapCellKind.Empty);
            Assert.AreEqual(0, map.RevealAround(center, 3f, 1f, Corridor));
            Assert.AreEqual(1, map.RevealAround(center, 3f, 2f, Corridor));
            Assert.IsTrue(map.IsExplored(0, 2));

            Assert.Greater(map.RevealAround(center, 4f, 2f, Corridor), 0);
            Assert.Greater(map.RevealAround(new Vector2(-0.25f, 0.25f), 4f, 2f, Corridor), 0);
            Assert.IsTrue(map.IsExplored(-5, 0));
        }

        [Test]
        public void RevealAround_PersistsExploration_AndDoesNotLeakThroughSolidWalls()
        {
            var map = new MinimapMapData(1f);

            // Two adjacent rooms separated by a vertical solid wall at x = 0:
            // Left room: x in [-5..-1], y in [0..4]; Right hidden room: x in [1..5], y in [0..4]; surrounded by solid rock.
            MinimapCellKind Sampler(int cx, int cy)
            {
                bool inLeftRoom = cx >= -5 && cx <= -1 && cy >= 0 && cy <= 4;
                bool inRightRoom = cx >= 1 && cx <= 5 && cy >= 0 && cy <= 4;
                return (inLeftRoom || inRightRoom) ? MinimapCellKind.Empty : MinimapCellKind.Solid;
            }

            int revealed = map.RevealAround(new Vector2(-2.5f, 2.5f), 8f, 8f, Sampler);

            Assert.Greater(revealed, 0);
            Assert.IsTrue(map.IsExplored(-3, 2), "Player room should be explored.");
            Assert.IsFalse(map.IsExplored(2, 2), "Hidden room behind solid wall must stay fogged.");
            Assert.IsTrue(map.IsSampled(0, 2), "Wall bordering explored room should be sampled for cyan outline.");

            // Moving elsewhere keeps previously explored room permanently revealed.
            map.RevealAround(new Vector2(2.5f, 2.5f), 8f, 8f, Sampler);
            Assert.IsTrue(map.IsExplored(-3, 2), "Previously explored room must persist.");
            Assert.IsTrue(map.IsExplored(2, 2), "Newly visited room should now be explored.");
        }

        [Test]
        public void RenderWindow_DrawsDeadCellsSilhouetteOutlinePlatformsChainsAndGatedMarkers()
        {
            var map = new MinimapMapData(1f);

            // Room interior x in [2..16], y in [2..8] with solid walls around it,
            // a one-way platform at (7, 5), and a climbable chain at (10, 3..7).
            MinimapCellKind Sampler(int cx, int cy)
            {
                if (cx < 2 || cx > 16 || cy < 2 || cy > 8)
                    return MinimapCellKind.Solid;
                if (cx == 10 && cy >= 3 && cy <= 7)
                    return MinimapCellKind.Climbable;
                if (cx == 7 && cy == 5)
                    return MinimapCellKind.OneWay;
                return MinimapCellKind.Empty;
            }

            map.RevealAround(new Vector2(9.5f, 4.5f), 16f, 10f, Sampler);

            var markers = new List<MinimapMarker>
            {
                new(new Vector2(3.5f, 4.5f), MinimapMarkerKind.Player),
                new(new Vector2(12.5f, 4.5f), MinimapMarkerKind.Enemy),     // inside explored room
                new(new Vector2(22.5f, 4.5f), MinimapMarkerKind.Enemy),     // far unexplored room
                new(new Vector2(7.5f, 2.5f), MinimapMarkerKind.Scroll),     // explored scroll
                new(new Vector2(16.2f, 2.5f), MinimapMarkerKind.Exit),      // explored exit against east wall
                new(new Vector2(14.5f, 5.5f), MinimapMarkerKind.Weapon),   // explored weapon
                new(new Vector2(22.5f, 7.5f), MinimapMarkerKind.Weapon),   // weapon under fog
                new(new Vector2(11.5f, 7.5f), MinimapMarkerKind.Chest),   // explored chest
                new(new Vector2(24.5f, 5.5f), MinimapMarkerKind.Chest),   // chest under fog
                new(new Vector2(5.5f, 6.5f), MinimapMarkerKind.TeleportLocked),
                new(new Vector2(8.5f, 6.5f), MinimapMarkerKind.Teleport),
                new(new Vector2(24.5f, 8.5f), MinimapMarkerKind.TeleportLocked),
                new(new Vector2(3.5f, 7.5f), MinimapMarkerKind.ExitLocked),
                new(new Vector2(24.5f, 2.5f), MinimapMarkerKind.ExitLocked),
                new(new Vector2(11.5f, 3.5f), MinimapMarkerKind.TeleportUnvisited),
                new(new Vector2(21.5f, 8.5f), MinimapMarkerKind.TeleportUnvisited),
            };

            const int width = 26;
            const int height = 12;
            var pixels = new Color32[width * height];
            map.RenderWindow(pixels, width, height, 0, 0, markers, 1f);

            Color32 At(int x, int y) => pixels[y * width + x];

            // Deep solid rock (no explored air neighbor) stays transparent void.
            Assert.AreEqual(MinimapMapData.ColorVoid, At(0, 0), "Deep rock outside room must stay void.");

            // Solid floor directly below explored air gets brightest FloorRim color.
            Assert.AreEqual(MinimapMapData.ColorFloorRim, At(3, 1), "Floor rim below explored room should highlight cyan.");

            // Solid side wall bordering explored air gets WallOutline color.
            Assert.AreEqual(MinimapMapData.ColorWallOutline, At(1, 5), "Side wall bordering explored room should outline cyan.");

            // Explored interior room air gets slate-blue room fill; ceiling-adjacent air gets room shade.
            Assert.AreEqual(MinimapMapData.ColorRoomFill, At(2, 6), "Explored room interior should render Dead Cells slate blue.");
            Assert.AreEqual(MinimapMapData.ColorRoomShade, At(7, 8), "Air directly beneath solid ceiling should use subtle room shade.");

            // One-way platform and climbable chain use their distinct Dead Cells colors.
            Assert.AreEqual(MinimapMapData.ColorOneWay, At(7, 5), "One-way platform should render ice-teal.");
            Assert.AreEqual(MinimapMapData.ColorClimbable, At(10, 5), "Climbable chain should render amber gold.");

            // Markers: player always visible, explored enemy/scroll/exit visible, unexplored enemy hidden.
            Assert.AreEqual(MinimapMapData.ColorPlayerCore, At(3, 4), "Player marker core should render on top.");
            Assert.AreEqual(MinimapMapData.ColorEnemy, At(12, 4), "Enemy in explored room should appear.");
            Assert.AreEqual(MinimapMapData.ColorVoid, At(22, 4), "Enemy in unexplored area must stay hidden.");
            Assert.AreEqual(MinimapMapData.ColorScrollCore, At(7, 2), "Scroll in explored room should appear.");
            Assert.AreEqual(MinimapMapData.ColorExitCore, At(16, 3), "Exit arch in explored room should appear.");
            Assert.AreEqual(MinimapMapData.ColorWeapon, At(14, 5), "Weapon in explored room should appear.");
            Assert.AreEqual(MinimapMapData.ColorVoid, At(22, 7), "Weapon under fog must stay hidden.");
            Assert.AreEqual(MinimapMapData.ColorChest, At(11, 7), "Chest in explored room should appear.");
            Assert.AreEqual(MinimapMapData.ColorVoid, At(24, 5), "Chest under fog must stay hidden.");
            Assert.AreEqual(MinimapMapData.ColorTeleportLocked, At(5, 7), "Locked portal should have a muted rim.");
            Assert.AreEqual(MinimapMapData.ColorRoomFill, At(5, 6), "Locked portal should have a hollow center.");
            Assert.AreEqual(MinimapMapData.ColorPlayerCore, At(8, 6), "Ready portal should have a lit center.");
            Assert.AreEqual(MinimapMapData.ColorVoid, At(24, 9), "Portal under fog must stay hidden.");
            Assert.AreEqual(MinimapMapData.ColorExitLocked, At(3, 8), "Locked exit should have a crossbar.");
            Assert.AreEqual(MinimapMapData.ColorVoid, At(24, 3), "Exit under fog must stay hidden.");
            Assert.AreEqual(MinimapMapData.ColorTeleportUnvisited, At(11, 3), "An explored but unvisited portal should use its own marker.");
            Assert.AreEqual(MinimapMapData.ColorVoid, At(21, 8), "Unvisited portal under fog must stay hidden.");
        }

        [Test]
        public void RedrawPlayers_MatchesFullRasterAcrossPulseLevelsAndClippedEdges()
        {
            var map = new MinimapMapData(1f);
            map.RevealAround(Vector2.zero, 8f, 8f, (_, _) => MinimapCellKind.Empty);
            const int width = 11;
            const int height = 7;
            var expected = new Color32[width * height];
            var actual = new Color32[width * height];
            var markers = new List<MinimapMarker>
            {
                new(Vector2.zero, MinimapMarkerKind.Enemy),
                new(Vector2.zero, MinimapMarkerKind.Player),
                new(new Vector2(-5, -3), MinimapMarkerKind.Player),
                new(new Vector2(6, 3), MinimapMarkerKind.Player),
            };

            map.RenderWindow(actual, width, height, -5, -3, markers, 0f);
            for (int bucket = 10; bucket >= 0; bucket--)
            {
                float pulse = bucket * 0.1f;
                map.RenderWindow(expected, width, height, -5, -3, markers, pulse);
                map.RedrawPlayers(actual, width, height, -5, -3, markers, pulse);
                CollectionAssert.AreEqual(expected, actual);
            }
        }

        [Test]
        public void RedrawPlayers_ValidatesBufferAndIgnoresNullEmptyOrNonPlayerMarkers()
        {
            var map = new MinimapMapData(1f);
            map.RevealAround(Vector2.zero, 4f, 4f, (_, _) => MinimapCellKind.Empty);
            const int width = 5;
            const int height = 5;
            var baseline = new Color32[width * height];
            var markers = new List<MinimapMarker>
            {
                new(Vector2.zero, MinimapMarkerKind.Enemy),
                new(new Vector2(1, 0), MinimapMarkerKind.Chest),
            };
            map.RenderWindow(baseline, width, height, -2, -2, markers, 0f);
            var actual = (Color32[])baseline.Clone();

            Assert.Throws<System.ArgumentException>(() => map.RedrawPlayers(null, width, height, -2, -2, markers, 0.5f));
            Assert.Throws<System.ArgumentException>(() => map.RedrawPlayers(new Color32[width * height - 1], width, height, -2, -2, markers, 0.5f));
            Assert.Throws<System.ArgumentException>(() => map.RedrawPlayers(actual, -1, height, -2, -2, markers, 0.5f));
            Assert.Throws<System.ArgumentException>(() => map.RedrawPlayers(actual, width, -1, -2, -2, markers, 0.5f));

            Assert.DoesNotThrow(() => map.RedrawPlayers(actual, width, height, -2, -2, null, 0.5f));
            CollectionAssert.AreEqual(baseline, actual, "Null markers must leave cached pixels untouched.");

            Assert.DoesNotThrow(() => map.RedrawPlayers(actual, width, height, -2, -2, System.Array.Empty<MinimapMarker>(), 0.5f));
            CollectionAssert.AreEqual(baseline, actual, "Empty markers must leave cached pixels untouched.");

            Assert.DoesNotThrow(() => map.RedrawPlayers(actual, width, height, -2, -2, markers, 0.5f));
            CollectionAssert.AreEqual(baseline, actual, "Non-player markers must leave cached pixels untouched.");

            Assert.DoesNotThrow(() => map.RedrawPlayers(System.Array.Empty<Color32>(), 0, 0, 0, 0, markers, 0.5f));
        }

        [Test]
        public void MinimapOverlayView_BuildsCornerAndTogglesFullscreenWithClampedZoom()
        {
            var host = new GameObject("MinimapTestHost");
            var tex = new Texture2D(32, 20, TextureFormat.RGBA32, false);
            try
            {
                var view = new MinimapOverlayView(host.transform, tex, new Vector2(288f, 176f));
                Assert.IsFalse(view.IsFullMapOpen, "Fullscreen overlay should start closed.");

                // All non-interactive graphics must have raycastTarget disabled so gameplay clicks pass through.
                foreach (var graphic in host.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                    Assert.IsFalse(graphic.raycastTarget, $"Minimap graphic '{graphic.name}' should not block raycasts.");

                view.SetFullMapOpen(true);
                Assert.IsTrue(view.IsFullMapOpen);

                view.AdjustZoom(10f);
                Assert.AreEqual(5f, view.Zoom, 0.001f, "Zoom should clamp at max 5x.");

                view.AdjustZoom(-20f);
                Assert.AreEqual(1f, view.Zoom, 0.001f, "Zoom should clamp at min 1x.");

                view.SetFullMapOpen(false);
                Assert.IsFalse(view.IsFullMapOpen);
            }
            finally
            {
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(host);
            }
        }
    }
}
