using System.Collections.Generic;
using System.Threading.Tasks;
using Tmds.DBus;

// Tmds.DBus 會在執行時產生這些介面的實作，所以必須是 public。
namespace CoolSleep.Linux.DBus
{
    [DBusInterface("org.mpris.MediaPlayer2.Player")]
    public interface IMprisPlayer : IDBusObject
    {
        Task<IDictionary<string, object>> GetAllAsync();
    }

    [DBusInterface("org.freedesktop.ScreenSaver")]
    public interface IScreenSaver : IDBusObject
    {
        Task<uint> InhibitAsync(string applicationName, string reason);
        Task UnInhibitAsync(uint cookie);
    }
}
