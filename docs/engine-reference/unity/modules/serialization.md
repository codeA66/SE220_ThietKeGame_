# Unity 6.3 — Save & Serialization Module Reference

**Last verified:** 2026-11-27
**Engine target:** Unity 6.0–6.3 LTS (`6000.x`, .NET Standard 2.1 / C# 9)

---

## Overview

Unity runtime save and serialization options:
- **`JsonUtility`** (RECOMMENDED for simple DTOs): Fast engine-native serializer bound to `[Serializable]` structs/classes with fixed schemas and zero polymorphic type execution.
- **`System.Text.Json.JsonSerializer`** (RECOMMENDED for nested dictionaries/polymorphic DTOs with explicit `[JsonDerivedType]`): Safe, high-performance .NET serializer.
- **Newtonsoft `Json.NET` (`com.unity.nuget.newtonsoft-json`)**: Safe ONLY with `TypeNameHandling.None` (default). Never enable `TypeNameHandling.All`, `Auto`, or `Objects` on untrusted save data.
- **`ScriptableObject`**: Authoring-time read-only game config assets — never mutate as a runtime player save store in shipping builds.
- **`PlayerPrefs`**: Non-sensitive local preferences (audio volume, display settings) — never store currencies, progression, or credentials here.

**Forbidden / Unsafe Serializers (RCE Risk):**
- **`BinaryFormatter`**, **`SoapFormatter`**, **`NetDataContractSerializer`**, **`LosFormatter`**: Arbitrary code execution via gadget chains on untrusted bytes — prohibited in all runtime save/network paths.

---

## Safe Save File Pattern (`Application.persistentDataPath`)

```csharp
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class SaveSlotDto
{
    public int schema_version = 1;
    public int player_health = 100;
    public int gold = 0;
}

public static class SafeSaveStorage
{
    private const int MaxSaveBytes = 4 * 1024 * 1024; // 4 MB cap

    public static string ResolveSafeSlotPath(string slotId)
    {
        // Strip path separators to prevent directory traversal outside persistentDataPath
        string safeName = Path.GetFileName(slotId ?? string.Empty);
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Contains(".."))
            throw new ArgumentException("Invalid save slot identifier.");

        string root = Path.GetFullPath(Application.persistentDataPath);
        string full = Path.GetFullPath(Path.Combine(root, $"{safeName}.sav.json"));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Save path escaped persistentDataPath.");
        return full;
    }

    public static SaveSlotDto LoadValidated(string slotId, byte[] hmacKey)
    {
        string path = ResolveSafeSlotPath(slotId);
        FileInfo info = new FileInfo(path);
        if (!info.Exists || info.Length > MaxSaveBytes)
            throw new InvalidDataException("Save missing or exceeds size ceiling.");

        string json = File.ReadAllText(path, Encoding.UTF8);
        SaveSlotDto dto = JsonUtility.FromJson<SaveSlotDto>(json) ?? new SaveSlotDto();

        // Clamp gameplay bounds after deserialization
        dto.player_health = Mathf.Clamp(dto.player_health, 0, 9999);
        dto.gold = Mathf.Max(0, dto.gold);
        return dto;
    }
}
```

---

## Security Audit Floor Patterns (`ags-diagnose security`)

Scan `Assets/**/*.cs` for these sourced serialization and file I/O entrypoints:
- **Unity & JSON Serializers**: `JsonUtility`, `FromJson`, `FromJsonOverwrite`, `JsonSerializer`, `JsonConvert`, `TypeNameHandling`, `PlayerPrefs`
- **Unsafe .NET Deserializers (CRITICAL if reachable)**: `BinaryFormatter`, `SoapFormatter`, `NetDataContractSerializer`, `XmlSerializer`, `Assembly.Load`, `Activator.CreateInstance`
- **File & Path I/O**: `Application.persistentDataPath`, `Application.streamingAssetsPath`, `File.ReadAllText`, `File.ReadAllBytes`, `File.WriteAllText`, `File.Open`, `FileStream`, `StreamReader`, `BinaryReader`

### Mandatory Security Checks
1. **No polymorphic type resolution**: Reject `BinaryFormatter` and `TypeNameHandling != TypeNameHandling.None`.
2. **Path traversal guard**: Any player-entered profile or slot name passed to `Path.Combine` with `Application.persistentDataPath` MUST sanitize via `Path.GetFileName` and verify `Path.GetFullPath` stays inside the save root.
3. **Size & bounds validation**: Enforce maximum file byte length before reading into memory, validate `schema_version`, and clamp loaded numeric stats to legal GDD bounds.
4. **Atomic writes**: Write to `<slot>.tmp` and replace via `File.Replace` / `File.Move` so crash mid-save never corrupts the existing slot.

---

## Sources
- https://docs.unity3d.com/6000.0/Documentation/Manual/script-serialization.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/JsonUtility.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Application-persistentDataPath.html
- https://learn.microsoft.com/en-us/dotnet/standard/serialization/binaryformatter-security-guide
