namespace BookDB.Mobile.Identity;

/// <summary>Persists the single paired identity in app-private storage. The private key lives in the sandbox
/// only, which is enough on a home network: reading it takes root on the device.</summary>
public interface IIdentityStore
{
    bool HasIdentity { get; }

    DeviceIdentity? Load();

    void Save(DeviceIdentity identity);

    void Clear();
}
