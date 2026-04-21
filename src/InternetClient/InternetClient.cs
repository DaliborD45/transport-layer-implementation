/**
 * @file InternetClient.cs
 * @brief Class that implements needed methods related to IP addresses
 * @author Dalibor Detko
 */
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;


class InternetClient (){
    /**
     * @brief Gets the IPv4 address of the given server name
     * @param serverName The server name to resolve
     */
    public static IPAddress GetIPAddress(string serverName)
    {
        var addresses = Dns.GetHostAddresses(serverName);

        foreach (var addr in addresses)
        {
            if (addr.AddressFamily == AddressFamily.InterNetwork)
            {
                return addr; 
            }
        }

        throw new Exception($"No IPv4 address found for {serverName}");
    }

    /**
     * @brief Gets the IPv4 address of the given network interface
     * @param interfaceName The name of the network interface
     */
    public static string GetIPv4FromInterface(string interfaceName)
    {
        var interfaces = NetworkInterface.GetAllNetworkInterfaces();

        foreach (var iface in interfaces)
        {
            if (iface.Name.Equals(interfaceName, StringComparison.OrdinalIgnoreCase) &&
                iface.OperationalStatus == OperationalStatus.Up)
            {
                var ipProps = iface.GetIPProperties();

                var address = ipProps.UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address.ToString())
                    .FirstOrDefault();

                return address ?? "127.0.0.1";
            }
        }

        return "127.0.0.1";
    }
}
