using System;
using Microsoft.Xna.Framework;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

public static class MovementHelper
{
    private static int _lastSlideX;
    private static int _lastSlideY;
    private static int _slideMemoryTicks;

    public static bool TryStepToward(NPC npc, Vector2 targetPos, float speed)
    {
        if (_slideMemoryTicks > 0)
            _slideMemoryTicks--;
        else
        {
            _lastSlideX = 0;
            _lastSlideY = 0;
        }
        GameLocation? loc = npc.currentLocation;
        if (loc == null)
            return false;

        npc.willDestroyObjectsUnderfoot = false;

        // Jika telanjur terdesak masuk ke ubin tebing/tidak valid, tarik balik ke ubin aman dulu
        if (!MapTileHelper.IsTileWalkable(loc, npc.TilePoint))
        {
            MapTileHelper.SnapNpcOutOfInvalidTile(npc);
            return false;
        }

        Vector2 diff = targetPos - npc.Position;
        if (diff.LengthSquared() < 4f)
            return false;

        diff.Normalize();
        Vector2 step = diff * speed;

        // 1. Coba langkah langsung (hanya jika tidak memotong sudut diagonal tebing/pagar)
        if (CanMoveTo(npc, loc, npc.Position + step))
        {
            npc.Position += step;
            UpdateFacing(npc, diff);
            AnimateWalk(npc);
            return true;
        }

        // 2. Geser sumbu X saja jika Y terhalang (pertahankan arah geser terakhir agar tidak mondar-mandir; reset jika mentok)
        int signX = _lastSlideX != 0 ? _lastSlideX : Math.Sign(diff.X);
        if (signX != 0 && (Math.Abs(diff.X) > 0.1f || _lastSlideX != 0))
        {
            Vector2 stepX = new(signX * speed, 0f);
            if (CanMoveTo(npc, loc, npc.Position + stepX))
            {
                _lastSlideX = signX;
                _lastSlideY = 0;
                _slideMemoryTicks = 30;
                npc.Position += stepX;
                UpdateFacing(npc, stepX);
                AnimateWalk(npc);
                return true;
            }
            _lastSlideX = 0;
            _slideMemoryTicks = 0;
        }

        // 3. Geser sumbu Y saja jika X terhalang (pertahankan arah geser terakhir agar tidak mondar-mandir; reset jika mentok)
        int signY = _lastSlideY != 0 ? _lastSlideY : Math.Sign(diff.Y);
        if (signY != 0 && (Math.Abs(diff.Y) > 0.1f || _lastSlideY != 0))
        {
            Vector2 stepY = new(0f, signY * speed);
            if (CanMoveTo(npc, loc, npc.Position + stepY))
            {
                _lastSlideY = signY;
                _lastSlideX = 0;
                _slideMemoryTicks = 30;
                npc.Position += stepY;
                UpdateFacing(npc, stepY);
                AnimateWalk(npc);
                return true;
            }
            _lastSlideY = 0;
            _slideMemoryTicks = 0;
        }

        // 4. Jika sumbu lurus maupun geser utama buntu, coba geser tegak lurus agar bisa memutari rintangan
        if (Math.Abs(diff.X) >= Math.Abs(diff.Y))
        {
            foreach (int dirY in new[] { 1, -1 })
            {
                Vector2 perpY = new(0f, dirY * speed);
                if (CanMoveTo(npc, loc, npc.Position + perpY))
                {
                    _lastSlideY = dirY;
                    _lastSlideX = 0;
                    _slideMemoryTicks = 25;
                    npc.Position += perpY;
                    UpdateFacing(npc, perpY);
                    AnimateWalk(npc);
                    return true;
                }
            }
        }
        else
        {
            foreach (int dirX in new[] { 1, -1 })
            {
                Vector2 perpX = new(dirX * speed, 0f);
                if (CanMoveTo(npc, loc, npc.Position + perpX))
                {
                    _lastSlideX = dirX;
                    _lastSlideY = 0;
                    _slideMemoryTicks = 25;
                    npc.Position += perpX;
                    UpdateFacing(npc, perpX);
                    AnimateWalk(npc);
                    return true;
                }
            }
        }

        return false;
    }

    private static bool CanMoveTo(NPC npc, GameLocation loc, Vector2 nextPos)
    {
        Point nextTile = new(
            (int)((nextPos.X + (Game1.tileSize / 2f)) / Game1.tileSize),
            (int)((nextPos.Y + (Game1.tileSize / 2f)) / Game1.tileSize)
        );
        if (!MapTileHelper.IsInsideMapBoundary(loc, nextTile, blockEdgeWarps: true))
            return false;
        if (loc.isWaterTile(nextTile.X, nextTile.Y))
            return false;

        Rectangle nextBox = new(
            (int)nextPos.X + 12,
            (int)nextPos.Y + 20,
            Game1.tileSize - 24,
            Game1.tileSize - 32
        );

        int leftTile = nextBox.Left / Game1.tileSize;
        int rightTile = nextBox.Right / Game1.tileSize;
        int topTile = nextBox.Top / Game1.tileSize;
        int bottomTile = nextBox.Bottom / Game1.tileSize;

        // Wajib seluruh ubin yang disentuh 4 sudut hitbox lolos validasi MapTileHelper (termasuk tebing Buildings/Back2)
        for (int tx = leftTile; tx <= rightTile; tx++)
        {
            for (int ty = topTile; ty <= bottomTile; ty++)
            {
                if (!MapTileHelper.IsTileWalkable(loc, new Point(tx, ty)))
                    return false;
            }
        }

        // Anti potong sudut zigzag (diagonal corner-cutting):
        // Jika pusat tile berpindah secara diagonal, kedua ubin tegak lurus di sisinya WAJIB walkable
        Point curTile = npc.TilePoint;
        Point nextCenterTile = new(
            (int)((nextPos.X + Game1.tileSize / 2f) / Game1.tileSize),
            (int)((nextPos.Y + Game1.tileSize / 2f) / Game1.tileSize)
        );
        if (nextCenterTile.X != curTile.X && nextCenterTile.Y != curTile.Y)
        {
            if (!MapTileHelper.IsTileWalkable(loc, new Point(nextCenterTile.X, curTile.Y))
                || !MapTileHelper.IsTileWalkable(loc, new Point(curTile.X, nextCenterTile.Y)))
                return false;
        }

        Character? probe = Game1.player;
        if (probe != null && loc.isCollidingPosition(nextBox, Game1.viewport, isFarmer: true, damagesFarmer: 0, glider: false, probe))
            return false;

        return true;
    }

    public static void UpdateFacing(NPC npc, Vector2 dir)
    {
        if (Math.Abs(dir.X) > Math.Abs(dir.Y))
            npc.FacingDirection = dir.X > 0 ? 1 : 3;
        else
            npc.FacingDirection = dir.Y > 0 ? 2 : 0;
    }

    private static void AnimateWalk(NPC npc)
    {
        if (npc.Sprite == null || Game1.currentGameTime == null)
            return;

        switch (npc.FacingDirection)
        {
            case 0:
                npc.Sprite.AnimateUp(Game1.currentGameTime, 0, "");
                break;
            case 1:
                npc.Sprite.AnimateRight(Game1.currentGameTime, 0, "");
                break;
            case 3:
                npc.Sprite.AnimateLeft(Game1.currentGameTime, 0, "");
                break;
            default:
                npc.Sprite.AnimateDown(Game1.currentGameTime, 0, "");
                break;
        }
    }
}