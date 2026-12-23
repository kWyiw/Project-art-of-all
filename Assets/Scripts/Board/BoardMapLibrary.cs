using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Flow;

namespace ProjectArtOfAll.Board
{
    /// <summary>One placed tile of a generated board.</summary>
    public readonly struct BoardMapCell
    {
        public BoardMapCell(
            int row,
            int column,
            TileType type,
            int ownerPlayerId = -1,
            bool forceStraight = false)
        {
            Row = row;
            Column = column;
            Type = type;
            OwnerPlayerId = ownerPlayerId;
            ForceStraight = forceStraight;
        }

        public int Row { get; }

        public int Column { get; }

        public TileType Type { get; }

        public int OwnerPlayerId { get; }

        /// <summary>三向连线的格子，但走到这里只能直行（不算岔路口）。</summary>
        public bool ForceStraight { get; }
    }

    /// <summary>One walkable link between two tiles of a generated board.</summary>
    public readonly struct BoardMapEdge
    {
        public BoardMapEdge(int rowA, int columnA, int rowB, int columnB)
        {
            RowA = rowA;
            ColumnA = columnA;
            RowB = rowB;
            ColumnB = columnB;
        }

        public int RowA { get; }

        public int ColumnA { get; }

        public int RowB { get; }

        public int ColumnB { get; }
    }

    /// <summary>Two warp gates of a generated board that teleport into each other.</summary>
    public readonly struct BoardMapTeleport
    {
        public BoardMapTeleport(int rowA, int columnA, int rowB, int columnB)
        {
            RowA = rowA;
            ColumnA = columnA;
            RowB = rowB;
            ColumnB = columnB;
        }

        public int RowA { get; }

        public int ColumnA { get; }

        public int RowB { get; }

        public int ColumnB { get; }
    }

    /// <summary>
    /// A board that is not baked into the scene. The grid convention is the one the map
    /// factory already uses: <see cref="BoardMapCell.Row"/> runs down the −Z axis and
    /// <see cref="BoardMapCell.Column"/> along +X.
    /// </summary>
    public sealed class BoardMapDefinition
    {
        public BoardMapDefinition(
            string id,
            string displayName,
            IReadOnlyList<BoardMapCell> cells,
            float rotationYDegrees,
            IReadOnlyList<BoardMapTeleport> teleports = null,
            IReadOnlyList<BoardMapEdge> edges = null,
            float tileScale = 1f)
        {
            Id = id;
            DisplayName = displayName;
            Cells = cells;
            RotationYDegrees = rotationYDegrees;
            Teleports = teleports ?? new BoardMapTeleport[0];
            Edges = edges ?? new BoardMapEdge[0];
            TileScale = tileScale <= 0f ? 1f : tileScale;
        }

        public string Id { get; }

        public string DisplayName { get; }

        public IReadOnlyList<BoardMapCell> Cells { get; }

        /// <summary>The whole board is spun around Y; 45° turns the square loop into a diamond.</summary>
        public float RotationYDegrees { get; }

        /// <summary>Warp gates that link into each other instead of all leading to one shared gate.</summary>
        public IReadOnlyList<BoardMapTeleport> Teleports { get; }

        /// <summary>
        /// Walkable links between tiles. An empty list means "link grid neighbours", which is
        /// what a plain block of tiles wants; shaped boards spell their links out.
        /// </summary>
        public IReadOnlyList<BoardMapEdge> Edges { get; }

        /// <summary>
        /// Multiplier on the scene tile size. A diagonal band of tiles needs slightly larger
        /// plates than a square grid so the band reads as one continuous ribbon.
        /// </summary>
        public float TileScale { get; }
    }

    /// <summary>Board layouts that are generated at runtime (everything except the baked board).</summary>
    public static class BoardMapLibrary
    {
        private static readonly Dictionary<string, BoardMapDefinition> Registry =
            new Dictionary<string, BoardMapDefinition>(StringComparer.Ordinal);
        private static bool defaultsRegistered;

        public static BoardMapDefinition SweetRing
        {
            get
            {
                EnsureDefaults();
                return Registry[MapCatalog.SweetRingId];
            }
        }

        /// <summary>Registers a generated board definition so runtime, UI, and editor tools can look it up by id.</summary>
        public static void Register(BoardMapDefinition definition)
        {
            if (definition == null || string.IsNullOrEmpty(definition.Id))
            {
                throw new ArgumentException("BoardMapDefinition and its Id must be non-empty.", nameof(definition));
            }

            EnsureDefaults();
            Registry[definition.Id] = definition;
        }

        /// <summary>Definition for a generated board, or null when the scene board should be used.</summary>
        public static BoardMapDefinition For(string mapId)
        {
            if (string.IsNullOrEmpty(mapId))
            {
                return null;
            }

            EnsureDefaults();
            if (string.Equals(mapId, MapCatalog.SweetRingNewId, StringComparison.Ordinal))
            {
                return Registry.TryGetValue(MapCatalog.SweetRingId, out BoardMapDefinition alias)
                    ? alias
                    : null;
            }

            return Registry.TryGetValue(mapId, out BoardMapDefinition definition)
                ? definition
                : null;
        }

        private static void EnsureDefaults()
        {
            if (defaultsRegistered)
            {
                return;
            }

            defaultsRegistered = true;
            BoardMapDefinition sweetRing = CreateSweetRing();
            Registry[sweetRing.Id] = sweetRing;
        }

        /// <summary>
        /// Builds a <see cref="BoardMapDefinition"/> from an ASCII sketch matrix.
        /// H = home, Y = reward, G = shop, R = monster, B = event, P = warp, N/W = neutral, '.' = empty.
        /// </summary>
        public static BoardMapDefinition CreateFromSketch(
            string id,
            string displayName,
            IReadOnlyList<string> sketchRows,
            Func<int, int, int> homeOwnerSelector = null,
            IReadOnlyList<MapCell> straightOnlyCells = null,
            IReadOnlyList<BoardMapTeleport> teleports = null,
            IReadOnlyList<BoardMapEdge> customEdges = null,
            float rotationYDegrees = 0f,
            float tileScale = 1f)
        {
            if (sketchRows == null || sketchRows.Count == 0)
            {
                throw new ArgumentException("Sketch rows must be non-empty.", nameof(sketchRows));
            }

            List<BoardMapCell> cells = new List<BoardMapCell>();
            int nextHomeOwner = 0;
            for (int row = 0; row < sketchRows.Count; row++)
            {
                string line = sketchRows[row] ?? string.Empty;
                for (int column = 0; column < line.Length; column++)
                {
                    char code = line[column];
                    if (code == '.')
                    {
                        continue;
                    }

                    int owner = -1;
                    if (code == 'H')
                    {
                        owner = homeOwnerSelector != null
                            ? homeOwnerSelector(row, column)
                            : nextHomeOwner++;
                    }

                    cells.Add(new BoardMapCell(
                        row,
                        column,
                        Parse(code),
                        owner,
                        ContainsCell(straightOnlyCells, row, column)));
                }
            }

            IReadOnlyList<BoardMapEdge> edges = customEdges ?? BuildGridNeighbourEdges(sketchRows);
            return new BoardMapDefinition(
                id,
                displayName,
                cells,
                rotationYDegrees,
                teleports,
                edges,
                tileScale);
        }

        private static List<BoardMapEdge> BuildGridNeighbourEdges(IReadOnlyList<string> sketchRows)
        {
            List<BoardMapEdge> edges = new List<BoardMapEdge>();
            for (int row = 0; row < sketchRows.Count; row++)
            {
                string line = sketchRows[row] ?? string.Empty;
                for (int column = 0; column < line.Length; column++)
                {
                    if (line[column] == '.')
                    {
                        continue;
                    }

                    if (column + 1 < line.Length && line[column + 1] != '.')
                    {
                        edges.Add(new BoardMapEdge(row, column, row, column + 1));
                    }

                    if (row + 1 < sketchRows.Count &&
                        sketchRows[row + 1] != null &&
                        column < sketchRows[row + 1].Length &&
                        sketchRows[row + 1][column] != '.')
                    {
                        edges.Add(new BoardMapEdge(row, column, row + 1, column));
                    }
                }
            }

            return edges;
        }

        private static bool ContainsCell(IReadOnlyList<MapCell> cells, int row, int column)
        {
            if (cells == null)
            {
                return false;
            }

            for (int index = 0; index < cells.Count; index++)
            {
                if (cells[index].Row == row && cells[index].Column == column)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The second board, transcribed cell by cell from the drawn sketch: 11 × 9 squares.
        /// H = home, Y = reward, G = shop, R = monster, B = event, P = warp, '.' = empty.
        /// </summary>
        private static readonly string[] SketchRows =
        {
            "....GBY....",
            "....Y.P....",
            "...HRYGH...",
            ".YPG...RYG.",
            ".B.Y...Y.B.",
            ".GYR...GPY.",
            "...HGYRH...",
            "....P.Y....",
            "....YBG....",
        };

        private static BoardMapDefinition CreateSweetRing()
        {
            List<BoardMapTeleport> teleports = new List<BoardMapTeleport>
            {
                new BoardMapTeleport(1, 6, 7, 4),
                new BoardMapTeleport(3, 2, 5, 8)
            };

            return CreateFromSketch(
                MapCatalog.SweetRingId,
                "map2",
                SketchRows,
                HomeOwnerFor,
                StraightOnlyCells,
                teleports,
                rotationYDegrees: 0f,
                tileScale: 1f);
        }

        /// <summary>
        /// 这四块怪物格虽然有三条连线，但按旧版map2规则只能直行；
        /// 右拐会让人回到顺时针方向。
        /// </summary>
        private static readonly MapCell[] StraightOnlyCells =
        {
            new MapCell(2, 4),
            new MapCell(3, 7),
            new MapCell(5, 3),
            new MapCell(6, 6)
        };

        /// <summary>The four home squares own one seat each, in the order the sketch numbers them.</summary>
        private static int HomeOwnerFor(int row, int column)        {
            if (row == 2 && column == 3)
            {
                return 0;
            }

            if (row == 6 && column == 3)
            {
                return 1;
            }

            if (row == 6 && column == 7)
            {
                return 2;
            }

            return 3;
        }

        private static TileType Parse(char code)
        {
            switch (code)
            {
                case 'H':
                    return TileType.Home;
                case 'R':
                    return TileType.Monster;
                case 'G':
                    return TileType.Shop;
                case 'P':
                    return TileType.Warp;
                case 'B':
                    return TileType.Event;
                case 'N':
                case 'W':
                    return TileType.Neutral;
                default:
                    return TileType.Reward;
            }
        }

    }
}
