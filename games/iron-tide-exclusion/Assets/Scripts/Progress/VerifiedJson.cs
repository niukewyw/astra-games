using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Versioned, bounded JSON records for local settings and best match results.
internal static class VerifiedJson
{
    [Serializable]
    private sealed class Envelope
    {
        public int format;
        public string kind, payload, sha256;
    }

    internal enum Record { Missing, Valid, Invalid, Unsupported }
    private const int Format = 1;
    private const int MaxBytes = 512 * 1024;
    private static readonly object Gate = new object();
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    internal static string DirectoryFor(string name)
    {
#if UNITY_EDITOR || TIDE_QA
        const bool diagnostic=true;
#else
        const bool diagnostic=false;
#endif
        return ProfileFolders.Location(Application.persistentDataPath,name,diagnostic);
    }

    internal static bool Save<T>(string path, T data, Func<T, Record> validate, out string error) where T : class
    {
        lock (Gate)
        {
            error = "";
            try
            {
                string payload = JsonUtility.ToJson(data);
                var envelope = new Envelope { format = Format, kind = typeof(T).Name, payload = payload, sha256 = Checksum(payload) };
                byte[] bytes = Utf8.GetBytes(JsonUtility.ToJson(envelope));
                if (bytes.Length > MaxBytes) { error = "record_too_large"; return false; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string backup = Path.ChangeExtension(path, ".bak");
                var current = Read(path, validate, out _);
                var previous = Read(backup, validate, out _);
                if (current == Record.Unsupported || previous == Record.Unsupported)
                { error = "unsupported_version"; return false; }
                // Seed on first save. Never rotate a damaged primary over a good backup.
                if (current != Record.Valid && previous != Record.Valid)
                    Commit(backup, null, validate, bytes);
                Commit(path, current == Record.Valid ? backup : null, validate, bytes);
                return true;
            }
            catch (Exception ex) when (StorageError(ex))
            {
                error = "write_failed_" + ex.GetType().Name;
                return false;
            }
        }
    }

    internal static bool Load<T>(string path, Func<T, Record> validate, out T data,
        out bool fromBackup, out string error) where T : class
    {
        data = null;
        fromBackup = false;
        error = "";
        lock (Gate)
        {
            try
            {
                var primary = Read(path, validate, out data);
                if (primary == Record.Valid) return true;
                // Do not silently roll a newer primary back to an older revision.
                if (primary == Record.Unsupported) { error = "unsupported_version"; return false; }
                var backup = Read(Path.ChangeExtension(path, ".bak"), validate, out data);
                if (backup == Record.Valid) { fromBackup = true; return true; }
                error = backup == Record.Unsupported ? "unsupported_version" :
                    primary == Record.Missing && backup == Record.Missing ? "not_found" : "invalid_record";
                return false;
            }
            catch (Exception ex) when (StorageError(ex))
            {
                error = "read_failed_" + ex.GetType().Name;
                return false;
            }
        }
    }

    private static bool StorageError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException ||
        ex is NotSupportedException || ex is ArgumentException || ex is CryptographicException ||
        ex is System.Security.SecurityException;

    private static void Commit<T>(string target, string backup, Func<T, Record> validate, byte[] bytes) where T : class
    {
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (Read(temp, validate, out _) != Record.Valid) throw new IOException("Cannot verify staged record.");
            if (File.Exists(target)) File.Replace(temp, target, backup);
            else File.Move(temp, target);
            created = false;
        }
        finally
        {
            if (created && File.Exists(temp)) File.Delete(temp);
        }
    }

    private static Record Read<T>(string path, Func<T, Record> validate, out T result) where T : class
    {
        result = null;
        try
        {
            string text;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                if (stream.Length <= 0 || stream.Length > MaxBytes) return Record.Invalid;
                using (var reader = new StreamReader(stream, Utf8, false)) text = reader.ReadToEnd();
            }
            var envelope = JsonUtility.FromJson<Envelope>(text);
            if (envelope == null || envelope.format < 1) return Record.Invalid;
            if (envelope.format > Format) return Record.Unsupported;
            if (envelope.kind != typeof(T).Name || string.IsNullOrEmpty(envelope.payload) ||
                !string.Equals(Checksum(envelope.payload), envelope.sha256, StringComparison.Ordinal)) return Record.Invalid;
            var data = JsonUtility.FromJson<T>(envelope.payload);
            if (data == null) return Record.Invalid;
            var status = validate(data);
            if (status == Record.Valid) result = data;
            return status;
        }
        catch (FileNotFoundException) { return Record.Missing; }
        catch (DirectoryNotFoundException) { return Record.Missing; }
        catch (ArgumentException) { return Record.Invalid; }
        catch (FormatException) { return Record.Invalid; }
    }

    // Detect accidental damage to the UTF-8 payload.
    private static string Checksum(string payload)
    {
        using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(payload)));
    }
}
