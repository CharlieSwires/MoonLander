using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class LandScapeGenTerrainImporter : EditorWindow
{
    private enum ImportMode { RawTerrain, ObjMeshes }

    [Serializable]
    private sealed class Settings
    {
        public int formatVersion;
        public string heightmap;
        public int resolution;
        public float size;
        public float originX;
        public float originZ;
        public float sizeX;
        public float sizeZ;
        public float baseY;
        public float heightRange;
    }

    private sealed class Tile
    {
        public string Path;
        public string Name;
        public Vector2Int Index;
        public bool Numbered;
        public Settings Metadata;
    }

    private static readonly Regex TileName = new Regex(@"^terrain([0-9]{1,8})-([0-9]{1,8})$");
    private static readonly int[] Resolutions = { 33, 65, 129, 257, 513, 1025 };
    private static readonly Vector2Int North = new Vector2Int(0, 1);

    [SerializeField] private string exportFolder = "";
    [SerializeField] private ImportMode mode;
    [SerializeField] private bool addMeshColliders = true;

    [MenuItem("Tools/LandScapeGen/Import Terrain...")]
    private static void Open()
    {
        GetWindow<LandScapeGenTerrainImporter>("LandScapeGen Import");
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            exportFolder = EditorGUILayout.TextField("Export folder", exportFolder);
            if (GUILayout.Button("Browse…", GUILayout.Width(85)))
            {
                string folder = EditorUtility.OpenFolderPanel("Select the LandScapeGen export folder", exportFolder, "");
                if (!string.IsNullOrEmpty(folder))
                    exportFolder = folder;
            }
        }

        mode = (ImportMode)EditorGUILayout.Popup("Import as", (int)mode,
            new[] { "RAW heightmaps (Unity Terrain)", "OBJ meshes" });
        if (mode == ImportMode.ObjMeshes)
            addMeshColliders = EditorGUILayout.Toggle("Add MeshColliders", addMeshColliders);

        using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(exportFolder)))
        {
            if (GUILayout.Button("Import into active scene"))
                ImportFolder();
        }
    }

    private void ImportFolder()
    {
        string assetFolder = null;
        GameObject root = null;
        try
        {
            if (!Directory.Exists(exportFolder))
                throw new DirectoryNotFoundException("Choose the folder containing the exported tile files.");

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Open the target scene before importing.");

            bool raw = mode == ImportMode.RawTerrain;
            List<Tile> tiles = FindTiles(exportFolder, raw ? ".json" : ".obj");
            if (raw)
            {
                foreach (Tile tile in tiles)
                    tile.Metadata = ReadSettings(tile);
                CheckRawAlignment(tiles);
            }

            string uniquePath = AssetDatabase.GenerateUniqueAssetPath("Assets/LandScapeGenTerrain");
            string guid = AssetDatabase.CreateFolder("Assets", Path.GetFileName(uniquePath));
            if (string.IsNullOrEmpty(guid))
                throw new IOException("Unity could not create the output asset folder.");
            assetFolder = AssetDatabase.GUIDToAssetPath(guid);

            root = new GameObject(Path.GetFileName(Path.GetFullPath(exportFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
            SceneManager.MoveGameObjectToScene(root, scene);

            var terrains = new Dictionary<Vector2Int, Terrain>();
            for (int i = 0; i < tiles.Count; i++)
            {
                Tile tile = tiles[i];
                if (EditorUtility.DisplayCancelableProgressBar("Importing LandScapeGen", tile.Name, (float)i / tiles.Count))
                    throw new OperationCanceledException();

                if (raw)
                    terrains.Add(tile.Index, ImportRaw(tile, assetFolder, root.transform));
                else
                    ImportObj(tile, assetFolder, root.transform, addMeshColliders);
            }

            foreach (var pair in terrains)
            {
                Vector2Int index = pair.Key;
                terrains.TryGetValue(index + Vector2Int.left, out Terrain left);
                terrains.TryGetValue(index + North, out Terrain top);
                terrains.TryGetValue(index + Vector2Int.right, out Terrain right);
                terrains.TryGetValue(index - North, out Terrain bottom);
                pair.Value.SetNeighbors(left, top, right, bottom);
            }

            AssetDatabase.SaveAssets();
            Undo.RegisterCreatedObjectUndo(root, "Import LandScapeGen tiles");
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
        }
        catch (Exception error)
        {
            if (root != null)
                DestroyImmediate(root);
            if (!string.IsNullOrEmpty(assetFolder) && !AssetDatabase.DeleteAsset(assetFolder))
                Debug.LogWarning("Could not remove the partial import at " + assetFolder);
            if (!(error is OperationCanceledException))
            {
                EditorUtility.DisplayDialog("LandScapeGen import failed", error.Message, "OK");
                Debug.LogException(error);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    private static List<Tile> FindTiles(string folder, string extension)
    {
        var tiles = new List<Tile>();
        foreach (string path in Directory.EnumerateFiles(folder))
        {
            if (!string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
                continue;

            string name = Path.GetFileNameWithoutExtension(path);
            Match match = TileName.Match(name);
            if (name == "terrain" || match.Success)
            {
                var index = match.Success
                    ? new Vector2Int(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value))
                    : Vector2Int.zero;
                tiles.Add(new Tile { Path = path, Name = name, Index = index, Numbered = match.Success });
            }
        }

        if (tiles.Count == 0)
            throw new InvalidDataException("No terrain or numbered terrain tile " + extension + " files were found.");
        if (tiles.Count > 1 && tiles.Any(tile => !tile.Numbered))
            throw new InvalidDataException("Choose a folder containing a single export. It contains both numbered and unnumbered files.");

        var indices = new HashSet<Vector2Int>(tiles.Select(tile => tile.Index));
        long width = tiles.Max(tile => tile.Index.x) - tiles.Min(tile => tile.Index.x) + 1L;
        long depth = tiles.Max(tile => tile.Index.y) - tiles.Min(tile => tile.Index.y) + 1L;
        if (indices.Count != tiles.Count || width * depth != tiles.Count)
            throw new InvalidDataException("The numbered tiles must form a rectangle with no missing or duplicate tiles.");

        return tiles.OrderBy(tile => tile.Index.y).ThenBy(tile => tile.Index.x).ToList();
    }

    private static Settings ReadSettings(Tile tile)
    {
        Settings settings = JsonUtility.FromJson<Settings>(File.ReadAllText(tile.Path));
        if (settings == null || settings.formatVersion != (tile.Numbered ? 2 : 1)
            || settings.heightmap != tile.Name + ".raw"
            || Array.IndexOf(Resolutions, settings.resolution) < 0)
            throw new InvalidDataException("Invalid format or heightmap filename in " + tile.Name + ".json.");

        if (!tile.Numbered)
        {
            settings.sizeX = settings.sizeZ = settings.size;
            settings.originX = settings.originZ = -settings.size / 2;
        }
        if (!IsFinite(settings.sizeX) || settings.sizeX <= 0
            || !IsFinite(settings.sizeZ) || settings.sizeZ <= 0
            || !IsFinite(settings.originX) || !IsFinite(settings.originZ) || !IsFinite(settings.baseY)
            || !IsFinite(settings.heightRange) || settings.heightRange <= 0)
            throw new InvalidDataException("Invalid dimensions or elevation in " + tile.Name + ".json.");

        var raw = new FileInfo(Path.Combine(Path.GetDirectoryName(tile.Path), settings.heightmap));
        if (!raw.Exists || raw.Length != 2L * settings.resolution * settings.resolution)
            throw new InvalidDataException(settings.heightmap + " is missing or its length does not match the resolution.");
        return settings;
    }

    private static void CheckRawAlignment(List<Tile> tiles)
    {
        var grid = tiles.ToDictionary(tile => tile.Index, tile => tile.Metadata);
        Settings reference = tiles[0].Metadata;
        foreach (Tile tile in tiles)
        {
            Settings here = tile.Metadata;
            bool sameHeightScale = here.resolution == reference.resolution
                && here.baseY == reference.baseY && here.heightRange == reference.heightRange;
            bool fitsRight = !grid.TryGetValue(tile.Index + Vector2Int.right, out Settings right)
                || (Matches(here.originX + here.sizeX, right.originX)
                    && Matches(here.originZ, right.originZ) && Matches(here.sizeZ, right.sizeZ));
            bool fitsTop = !grid.TryGetValue(tile.Index + North, out Settings top)
                || (Matches(here.originZ + here.sizeZ, top.originZ)
                    && Matches(here.originX, top.originX) && Matches(here.sizeX, top.sizeX));
            if (!sameHeightScale || !fitsRight || !fitsTop)
                throw new InvalidDataException("Tile metadata does not align at " + tile.Name + ". Use tiles from the same export.");
        }
    }

    private static Terrain ImportRaw(Tile tile, string folder, Transform parent)
    {
        Settings settings = tile.Metadata;
        int n = settings.resolution;
        byte[] raw = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(tile.Path), settings.heightmap));
        var heights = new float[n, n];
        int offset = 0;
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                heights[z, x] = (raw[offset] | (raw[offset + 1] << 8)) / 65535f;
                offset += 2;
            }
        }

        var data = new TerrainData();
        try
        {
            data.heightmapResolution = n;
            data.size = new Vector3(settings.sizeX, settings.heightRange, settings.sizeZ);
            data.SetHeights(0, 0, heights);
            AssetDatabase.CreateAsset(data, folder + "/" + tile.Name + ".asset");
        }
        catch
        {
            if (!AssetDatabase.Contains(data))
                DestroyImmediate(data);
            throw;
        }

        GameObject instance = Terrain.CreateTerrainGameObject(data);
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = new Vector3(settings.originX, settings.baseY, settings.originZ);
        instance.name = tile.Name;
        Terrain terrain = instance.GetComponent<Terrain>();
        terrain.allowAutoConnect = false;
        return terrain;
    }

    private static void ImportObj(Tile tile, string folder, Transform parent, bool addColliders)
    {
        string assetPath = folder + "/" + tile.Name + ".obj";
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        File.Copy(tile.Path, Path.Combine(projectRoot, assetPath));
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (model == null)
            throw new InvalidDataException("Unity could not import " + tile.Name + ".obj.");

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        instance.transform.SetParent(parent, false);
        instance.name = tile.Name;
        // LandScapeGen writes world-space vertices, so the meshes share a single object origin.
        instance.transform.localPosition = Vector3.zero;
        if (addColliders)
        {
            foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null && filter.GetComponent<MeshCollider>() == null)
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
        }
    }

    private static bool Matches(float first, float second)
    {
        return Mathf.Abs(first - second) <= 0.001f;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
