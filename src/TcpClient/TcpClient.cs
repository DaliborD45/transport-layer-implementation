/**
 * @file TcpClient.cs
 * @brief Tcp class that implements functionality of the tcp 
 * part of the chat client
 * @author Dalibor Detko
 */
using System.Net;
using System.Net.Sockets;
using ArgumentParserNamespace;
using System.Text;
using System.Text.RegularExpressions;
using ErrorCodesNamespace;

/**
 * @param options Options for the program
 */
class TcpClient(Options options){
    static bool isShuttingDown = false;
    static bool isRunning = true;
    static public string? USERNAME = "unknown";
    static public string? DISPLAY_NAME = "unknown";
    private bool isAuthMessage = false;
    private bool hasReplyMessageDelivered = false;
    private bool isInOpenState = false;

    /**
     * @brief Makes graceful shutdown on CTRL + C
     * @param socket The socket to be closed on shutdown
    */
    static void SetupGracefulShutdown(Socket socket)
    {
        Console.CancelKeyPress += (sender, e) =>
        {
            if (isShuttingDown) return;
            isShuttingDown = true;
            e.Cancel = true; 
            Bye(socket);
        };
    }
    
    /**
     * @brief Handles messages coming from server 
     * @param socket Socket that will be used for error handling
     * @param line Message from server
     */
    public void ProcessLine(Socket socket, string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;

        string normalized = line.Trim();

        if (normalized.StartsWith("MSG FROM ", StringComparison.OrdinalIgnoreCase))
        {
            var match = Regex.Match(normalized, @"^MSG FROM (.+?) IS (.+)$", RegexOptions.IgnoreCase);
            
            bool isDisplayNameValid = DataValidator.CheckDisplayName(match.Groups[1].Value);
            bool isMessageContentValid = DataValidator.CheckMessageContent(match.Groups[2].Value);



            if (match.Success && isDisplayNameValid && isMessageContentValid)
            {
                string displayName = match.Groups[1].Value;
                string message = match.Groups[2].Value;
                
                Console.WriteLine($"{displayName}: {message}");
            }
            else
            {
                Console.WriteLine($"ERROR: Malformed MSG line: {line}");
                Err(socket, "Malformed message format");
            }
        }
        else if (normalized.StartsWith("ERR FROM ", StringComparison.OrdinalIgnoreCase))
        {
            var match = Regex.Match(normalized, @"^ERR FROM (.+?) IS (.+)$", RegexOptions.IgnoreCase);

            bool isDisplayNameValid = DataValidator.CheckDisplayName(match.Groups[1].Value);
            bool isMessageContentValid = DataValidator.CheckMessageContent(match.Groups[2].Value);

            if (match.Success && isDisplayNameValid && isMessageContentValid)
            {
                string displayName = match.Groups[1].Value;
                string message = match.Groups[2].Value;
                Console.WriteLine($"ERROR FROM {displayName}: {message}");
            }
            else
            {
                Console.WriteLine($"ERROR: Malformed ERR line: {line}");
                Err(socket, "Malformed message format");
            }
        }
        else if (normalized.StartsWith("REPLY ", StringComparison.OrdinalIgnoreCase))
        {
            var match = Regex.Match(normalized, @"^REPLY (OK|NOK) IS (.+)$", RegexOptions.IgnoreCase);
 
            bool isMessageContentValid = DataValidator.CheckMessageContent(match.Groups[2].Value);

            if (match.Success && isMessageContentValid)
            {
                string status = match.Groups[1].Value.ToUpperInvariant();
                string message = match.Groups[2].Value;
                hasReplyMessageDelivered = true;

                if (status == "OK")
                {
                    Console.WriteLine($"Action Success: {message}");
                    if (isAuthMessage)
                    {
                        isInOpenState = true;
                        isAuthMessage = false;
                    }
                }
                else
                {
                    if (isAuthMessage)
                    {
                        isAuthMessage = false;
                        USERNAME = "unknown";
                        DISPLAY_NAME = "unknown";
                    }
                    Console.WriteLine($"Action Failure: {message}");
                }
            }
            else
            {
                Console.WriteLine($"ERROR: Malformed REPLY line: {line}");
                Err(socket, "Malformed message format");
            }
        }
        else if (normalized.StartsWith("BYE FROM ", StringComparison.OrdinalIgnoreCase))
        {
            var match = Regex.Match(normalized, @"^BYE FROM (.+)$", RegexOptions.IgnoreCase);
            bool isDisplayNameValid = DataValidator.CheckDisplayName(match.Groups[1].Value);

            if (match.Success && isDisplayNameValid)
            {
                string displayName = match.Groups[1].Value;

                if (displayName.Equals("Server", StringComparison.OrdinalIgnoreCase))
                {
                    Bye(socket);
                }
            }
            else
            {
                Err(socket, "Malformed message format");
                Console.WriteLine($"ERROR: Malformed BYE line: {line}");
            }
        }
        else
        {
            Console.WriteLine($"ERROR: Unknown message format: {line}");
            Err(socket, "Malformed message format");
        }
    }

    /**
     * @brief Starts a new thread to receive messages from the server
     * @param socket The socket to listen for incoming messages
     */
    public void StartReceiverThread(Socket socket)
    {
        new Thread(() =>
        {
            using var stream = new NetworkStream(socket);
            using var reader = new StreamReader(stream, Encoding.ASCII);

            try
            {
                string buffer = string.Empty;
                while (true)
                {
                    string? line = reader.ReadLine(); 
                    if (line == null) return; 
                    ProcessLine(socket,line);

                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"ERROR: Receiver failed: {ex.Message}");
            }
        }).Start();
    }
    
    /**
     * @brief Sends an error message to the server and performs a graceful shutdown
     */
    void Err(Socket socket, string errorMessage)
    {
        string message = $"ERR FROM {DISPLAY_NAME} IS {errorMessage}\r\n";
        byte[] data = Encoding.ASCII.GetBytes(message);
        SendMessage(socket, data, false);

        socket.Shutdown(SocketShutdown.Both);
        socket.Close();
        Environment.Exit((int)ErrorCodes.ErrorDuringPacketScanning);
    }

    /**
     * @brief Sends BYE message to the server
     */
    static void Bye(Socket socket)
    {
        try
        {
            string message = $"BYE FROM {DISPLAY_NAME}\r\n";
            byte[] data = Encoding.ASCII.GetBytes(message);

            socket.Send(data);
            socket.Shutdown(SocketShutdown.Both);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR during BYE: {ex.Message}");
        }
        finally
        {
            socket.Close();
            Environment.Exit((int)ErrorCodes.OK);
        }
    }

    /**
     * @brief Joins a channel on the server
     * @param socket  socket to send the JOIN message
     * @param channelId  ID of the channel to join
     * @param options Options for the connection
     */
    void Join(Socket socket,string channelId, Options options)
    {
        bool isChannelIdValid = DataValidator.CheckChannelID(channelId);
        bool isDisplayNameValid = DataValidator.CheckDisplayName(DISPLAY_NAME ?? "");
        
        if (!isChannelIdValid)
        {
            Console.WriteLine($"ERROR: Invalid channel ID: {channelId}");
            return;
        }

        if (!isDisplayNameValid)
        {
            Console.WriteLine($"ERROR: Invalid display name: {DISPLAY_NAME}");
            return;
        }

        string message = $"JOIN {(options.Dev ? $"discord.{channelId}" : $"{channelId}")} AS {DISPLAY_NAME}\r\n";
        byte[] data = Encoding.ASCII.GetBytes(message);
        SendMessage(socket, data, true);
    }

    /**
     * @brief Authenticates the user with the server
     * @param socket The socket to send the AUTH message
     * @param authToken The authentication token
     */
    void Authenticate(Socket socket, string authToken)
    {
        bool isUsernameValid = DataValidator.CheckUsername(USERNAME ?? "");
        bool isDisplayNameValid = DataValidator.CheckDisplayName(DISPLAY_NAME ?? "");
        bool isSecretValid = DataValidator.CheckSecret(authToken);

        // Check if the username, display name, and secret are valid
        if (!isUsernameValid)
        {
            Console.WriteLine($"ERROR: Invalid username: {USERNAME}");
            return;
        }
        if (!isDisplayNameValid)
        {
            Console.WriteLine($"ERROR: Invalid display name: {DISPLAY_NAME}");
            return;
        }
        if (!isSecretValid)
        {
            Console.WriteLine($"ERROR: Invalid secret: {authToken}");
            return;
        }

        // Send the AUTH message
        string message = $"AUTH {USERNAME} AS {DISPLAY_NAME} USING {authToken}\r\n";
        byte[] data = Encoding.ASCII.GetBytes(message);
        SendMessage(socket, data, true); 
    }

    /**
     * @brief Sends a message to the server and waits for a reply if needed
     * @param socket The socket to send the message
     * @param message The message to send
     * @param shouldWaitForReply Whether to wait for a reply from the server
     */
    void SendMessage(Socket socket, byte[] message, bool shouldWaitForReply)
    {
        hasReplyMessageDelivered = false;
        socket.Send(message);

        const int timeoutMs = 5000;
        int waited = 0;
        const int step = 10; 

        if (!shouldWaitForReply)
            return;
        
        while (waited < timeoutMs)
        {
            if (hasReplyMessageDelivered)
                break;

            Thread.Sleep(step);
            waited += step;
        }
        if (hasReplyMessageDelivered)
            return;

        Console.WriteLine("ERROR: Message not delivered");
        Err(socket, "Message not delivered");
    }

    static string FormatMessage(string message)
    {
        int MAX_MESSAGE_LENGTH = 60000;

        if (message.Length > MAX_MESSAGE_LENGTH)
        {
            message = message.Substring(0, MAX_MESSAGE_LENGTH);
        }
        return message;
    }

    /**
     * @brief Sends a message to the server
     * @param socket The socket to send the message
     * @param msgContent The message content
     */
    void Message(Socket socket, string msgContent)
    {
        bool isDisplayNameValid = DataValidator.CheckDisplayName(DISPLAY_NAME ?? "");
        bool isMessageContentValid = DataValidator.CheckMessageContent(msgContent);

        if (!isDisplayNameValid)
        {
            Console.WriteLine($"ERROR: Invalid display name: {DISPLAY_NAME}");
            return;
        }

        if (!isMessageContentValid)
        {
            Console.WriteLine($"ERROR: Invalid message content: {msgContent}");
            return;
        }

        msgContent = FormatMessage(msgContent);

        string message = $"MSG FROM {DISPLAY_NAME} IS {msgContent}\r\n";
        byte[] data = Encoding.ASCII.GetBytes(message);
        SendMessage(socket, data, false);
    }

    /**
     * @brief Main method for the tcp chat client
     */
    public void Chat()
    {

        if (string.IsNullOrWhiteSpace(options.Server)){
            Console.WriteLine("ERROR: Server address is required.");
            return;
        }
        
        //tun0 is my network interface name where is FIT VPN connected
        IPAddress srcIp = options.Dev ? IPAddress.Parse(InternetClient.GetIPv4FromInterface("tun0")): IPAddress.Any;

        IPAddress ipAddress = InternetClient.GetIPAddress(options.Server);
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

        socket.Bind(new IPEndPoint(srcIp, 0)); 

        try
        {

            var endPoint = new IPEndPoint(ipAddress, options.Port);
            socket.Connect(endPoint);
            SetupGracefulShutdown(socket);
            StartReceiverThread(socket);

            while (isRunning)
            {

                string? input = Console.ReadLine();

                // EOF triggers shutdown
                if (string.IsNullOrWhiteSpace(input))
                {
                    Bye(socket);
                    return;
                }
                    
                string[] parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string command = parts[0];

                switch (command)
                {
                    case "/auth":
                        if (isInOpenState)
                        {
                            Console.WriteLine("ERROR: Client is already authenticated");
                            break;
                        }
                        if (parts.Length != 4)
                        {
                            Console.WriteLine("Usage: /auth <username> <secret> <displayname>");
                        }
                        else
                        {
                            USERNAME = parts[1];
                            string secret = options.Dev ? "1fc7fef8-2a8c-4d85-9910-af5ea7efa7fd" : parts[2];
                            DISPLAY_NAME = parts[3];
                            isAuthMessage = true;
                            Authenticate(socket, secret);
                        }
                        break;

                    case "/join":
                        if (!isInOpenState)
                        {
                            Console.WriteLine("ERROR: Client is not in open state, please authenticate yourself");
                            break;
                        }

                        if (parts.Length != 2)
                        {
                            Console.WriteLine("Usage: /join <channelId>");
                        }
                        
                        Join(socket, parts[1],options);
                        break;

                    case "/rename":
                        DISPLAY_NAME = parts[1];
                        break;

                    case "/help":
                        Console.WriteLine("/auth <username> <secret> <displayname> - Authenticate");
                        Console.WriteLine("/join <channelId> - Join a channel");
                        Console.WriteLine("/rename <displayName> - Change your nickname");
                        Console.WriteLine("/help - Show this help message");
                        break;

                    case "/exit":
                        isRunning = false;
                        Bye(socket);
                        break;

                    default:
                        if (!isInOpenState)
                        {
                            Console.WriteLine("ERROR: Client is not in open state, please authenticate yourself");
                            break;
                        }
                        if (command.StartsWith('/'))
                        {
                            Console.WriteLine($"ERROR: Unknown command: {command}");
                            break;
                        }

                        Message(socket, input);

                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR: Exception: {ex.Message}");
        }
    }
}
