using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LinkCore;

public sealed class Device
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>SHA-256 of the key the phone signs in with. The key itself is only on the phone.</summary>
    public string KeyHash { get; set; } = "";
    public DateTime Added { get; set; }
    public DateTime LastSeen { get; set; }
}

/// <summary>The phones that may connect, and this PC's identity, kept in one folder.</summary>
public sealed class Devices
{
    readonly string _dir; readonly object _l = new();
    readonly Func<byte[], byte[]> _lock, _unlock;
    List<Device> _all = new();
    public Identity Identity { get; }
    public string Folder => _dir;

    /// <param name="protect">Encrypts the identity for this Windows user; left out in tests.</param>
    public Devices(string dir, Func<byte[], byte[]>? protect = null, Func<byte[], byte[]>? unprotect = null)
    {
        _dir = dir; _lock = protect ?? (b => b); _unlock = unprotect ?? (b => b);
        Directory.CreateDirectory(dir);
        var f = Path.Combine(dir, "identity.bin");
        Identity? id = null;
        if (File.Exists(f)) try { id = Identity.Load(_unlock(File.ReadAllBytes(f))); } catch { File.Move(f, f + ".broken", true); }
        if (id == null) { id = Identity.Create(); Put(f, _lock(id.Save())); }
        Identity = id;
        var p = Path.Combine(dir, "phones.json");
        if (File.Exists(p)) try { _all = JsonSerializer.Deserialize<List<Device>>(File.ReadAllText(p)) ?? new(); } catch { File.Move(p, p + ".broken", true); }
    }

    static void Put(string f, byte[] d) { var t = f + ".new"; File.WriteAllBytes(t, d); File.Move(t, f, true); }
    void Save() => Put(Path.Combine(_dir, "phones.json"), JsonSerializer.SerializeToUtf8Bytes(_all, new JsonSerializerOptions { WriteIndented = true }));

    public List<Device> All { get { lock (_l) return _all.ToList(); } }

    /// <summary>Remembers a phone and returns its key. Pairing again replaces the old key.</summary>
    public (Device, string Key) Add(string id, string name, string model)
    {
        var key = B64.To(RandomNumberGenerator.GetBytes(32));
        lock (_l)
        {
            _all.RemoveAll(d => d.Id == id);
            var d = new Device { Id = id, Name = name, Model = model, KeyHash = Hash(key), Added = DateTime.UtcNow, LastSeen = DateTime.UtcNow };
            _all.Add(d); Save();
            return (d, key);
        }
    }
    public Device? Check(string id, string key)
    {
        lock (_l)
        {
            var d = _all.FirstOrDefault(d => d.Id == id);
            return d != null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(d.KeyHash), Encoding.ASCII.GetBytes(Hash(key))) ? d : null;
        }
    }
    public void Seen(Device d, string name) { lock (_l) { d.LastSeen = DateTime.UtcNow; if (name.Length > 0) d.Name = name; if (_all.Contains(d)) Save(); } }
    public void Remove(string id) { lock (_l) { _all.RemoveAll(d => d.Id == id); Save(); } }
    static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
