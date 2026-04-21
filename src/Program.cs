/**
 * @file Program.cs
 * @brief Main class for chat client
 * @author Dalibor Detko
 */
using ArgumentParserNamespace;

class Program{
    static void Main(string[] args)
    {
        // Parse command line arguments
        var options = ArgumentParser.ParseArgs(args);        

        // Choose transport layer based on user input
        if (options.Transport == "tcp")
        {
            TcpClient tcpClient = new(options);
            tcpClient.Chat();
        }
        else if (options.Transport == "udp")
        {
            UdpClient udpClient = new(options);
            udpClient.Chat();
        }
    }
}
