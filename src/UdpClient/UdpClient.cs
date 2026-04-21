/**
 * @file UdpClient.cs
 * @brief Udp class that implements functionality of the udp 
 * part of the chat client
 * @author Dalibor Detko
 */
using System.Net;
using System.Net.Sockets;
using ArgumentParserNamespace;
using System.Text;
using ErrorCodesNamespace;

class UdpClient(Options options)
{
    private IPAddress serverIpAddress =  InternetClient.GetIPAddress(options.Server);
    
    private bool hasInitializedTermination = false;
    
    private string USERNAME = "unknown";

    private string DISPLAY_NAME = "unknown";

    private bool isErrorExit = false;
    private bool isAuthMessage = false;

    private bool isInOpenState = false;

    private ushort sentMessageId;

    private static HashSet<ushort> processedMessageIds = [];

    private static HashSet<ushort> processedConfirmsIds = [];
    
    private ushort sequenceNumber = 0;

    private bool isRunning = true;

    private const int HEADER_SIZE_WITHOUT_PAYLOAD = 3;

    private bool confirmPacketReceived = false;

    /**
     * @brief Helper function that adds null terminated ASCII strings to the header
     * @param fields The fields to add
     * @param header The header to add to
     * @param startAt The position to start adding at
     */
    static void AddNullTerminatedAscii(string[] fields, ref byte[] header, int startAt = 3)
    {
        int offset = startAt;
        foreach (var field in fields)
        {
            byte[] fieldBytes = Encoding.ASCII.GetBytes(field);
            
            // Truncate if needed
            if (offset + fieldBytes.Length + 1 > header.Length)
                throw new Exception("Payload too long");

            Buffer.BlockCopy(fieldBytes, 0, header, offset, fieldBytes.Length);
            offset += fieldBytes.Length;

            header[offset++] = 0x00; 
        }
    }

    /**
     * @brief Helper function that handles maximum message length
     * @param message The message to format
     */
    static string FormatMessage(string message)
    {
        int MAX_MESSAGE_LENGTH = 60000;

        if (message.Length > MAX_MESSAGE_LENGTH)
        {
            message = message.Substring(0, MAX_MESSAGE_LENGTH);
        }
        return message;
    }
    
    private static byte[] ToTwoBytes(ushort number)
    {
        byte[] bytes = BitConverter.GetBytes(number);

        // Convert to big-endian if needed, because we need it in network byte order
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(bytes);
        }

        return bytes;
    }
    
    static int CalculateHeaderSize(params string[] fields)
    {
        int payloadLength = fields.Sum(f => Encoding.ASCII.GetByteCount(f) + 1);
        return HEADER_SIZE_WITHOUT_PAYLOAD + payloadLength; // 3 bytes as header base, +1 for each null terminator
    }

    /**
     * @brief Helper function that checks if the message type requires confirmation
     * @param type The type of the message
     */
    static bool RequiresConfirm(MessageTypeEnum type)
    {
        return type switch
        {
            MessageTypeEnum.AUTH => true,
            MessageTypeEnum.JOIN => true,
            MessageTypeEnum.MSG => true,
            MessageTypeEnum.BYE => true,
            _ => false // CONFIRM, REPLY, PING, ERR no retry
        };
    }

    /**
     * @brief Sends a message to the server and waits for confirmation
     * @param socket The socket to send the message
     * @param message The message to send
     */
    void SendMessage(Socket socket, byte[] message)
    {
        if (serverIpAddress == null){
            return;
        }
        
        int retriesLeft = options.Retries + 1; // 1 initial send + 3 retries
        TimeSpan timeoutSpan = TimeSpan.FromMilliseconds(options.Timeout);
       
        MessageTypeEnum type = (MessageTypeEnum)message[0];
        IPEndPoint serverEndpoint = new IPEndPoint(serverIpAddress, options.Port);

        if (!RequiresConfirm(type))
        {
            try
            {
                socket.SendTo(message, serverEndpoint);
            }
            catch (Exception e)
            {
                Console.WriteLine($"ERROR: Failed to send message {e}");
            }
            return;
        }
     
        bool confirmed = false;
        confirmPacketReceived = false;
        while (retriesLeft-- > 0 && !confirmed)
        {   
            try
            {
                socket.SendTo(message, serverEndpoint);
                sentMessageId = (ushort)((message[1] << 8) | message[2]);
            }
            catch (Exception e)
            {
                
                Console.WriteLine($"ERROR: Failed to send message in retry {e}");
                break;
            }
         
            DateTime start = DateTime.Now;

            while ((DateTime.Now - start) < timeoutSpan)
            {
                //check if we received CONFIRM in ReceiverThread
                if(confirmPacketReceived)
                {
                    confirmed = true;
                    break;
                }

                Thread.Sleep(10);
            }
        }

        //if we dont get CONFIRM, exit with error code
        if (!confirmPacketReceived)
        {
            Console.WriteLine($"ERROR: No confirmation received for message {sentMessageId}");
            Environment.Exit((int)ErrorCodes.ErrorDuringPacketScanning);
        }
    }

    /**
     * @brief Creates a header for our protocol
     * @param messageType The type of the message
     * @param payload The payload of the message
     */
    private byte[] CreateHeader(MessageTypeEnum messageType, string[] payload)
    {

        int headerLength = CalculateHeaderSize(payload);
        byte[] header = new byte[headerLength];

        byte[] seqNum = ToTwoBytes(sequenceNumber);

        sequenceNumber = (ushort)(sequenceNumber + 1);

        byte[] pseudoHeader = [(byte)messageType, seqNum[0], seqNum[1]];

        Buffer.BlockCopy(pseudoHeader, 0, header, 0, HEADER_SIZE_WITHOUT_PAYLOAD);

        if (payload.Length > 0)
        {
            AddNullTerminatedAscii(payload, ref header, HEADER_SIZE_WITHOUT_PAYLOAD);
        }
        return header;
    }

    /**
     * @brief Creates a header for CONFIRM message
     * @param message The message from which we are creating the header
     */
    private static byte[] CreateConfirmHeader(byte[] message)
    {
        byte[] header =
        [
            (byte)MessageTypeEnum.CONFIRM,
            message[1], // seqNum
            message[2], // seqNum
        ];
        return header;
    }

    /**
     * @brief Sends an error message to the server and exits
     * @param socket The socket to send the message
     * @param serverEndPoint The endpoint of the server
     * @param errorMessage The error message to send
     */
    private void SendErrorMessage(Socket socket, IPEndPoint serverEndPoint, string errorMessage)
    {
        byte[] header = CreateHeader(MessageTypeEnum.ERROR, [DISPLAY_NAME,errorMessage]);
        try
        {
            socket.SendTo(header, serverEndPoint);
        }
        catch (Exception e)
        {
            Console.WriteLine($"ERROR: Failed to send error message {e}");
        }
        finally
        {
            socket.Close();
            Environment.Exit((int)ErrorCodes.ErrorDuringPacketScanning);
        }
    }

    /**
     * @brief Confirms the message received from the server
     * @param socket Socket to send the confirmation
     * @param message received message
     * @param serverEndPoint endpoint of the server
     */
    private void ConfirmMessage(Socket socket, byte[] message, IPEndPoint serverEndPoint)
    {
                        
        byte messageType = message[0];
        ushort messageId = (ushort)((message[1] << 8) | message[2]);        

        if (hasInitializedTermination && messageType == (byte)MessageTypeEnum.CONFIRM)
        {
            isRunning = false;
            socket.Close();
            if (isErrorExit)
            {
                Environment.Exit((int)ErrorCodes.ErrorDuringPacketScanning);
            }
            else
            {
                Environment.Exit((int)ErrorCodes.OK);
            }
        }
       
        
        if (serverEndPoint.Port != options.Port)
        {
            options.Port = serverEndPoint.Port;
        }

        if (messageType != (byte)MessageTypeEnum.CONFIRM){
            byte[] header = CreateConfirmHeader(message);
            SendMessage(socket, header);
        }

        if (messageType == (byte)MessageTypeEnum.CONFIRM)
        {
            processedConfirmsIds.Add(messageId);
        }
       

        if (messageType == (byte)MessageTypeEnum.CONFIRM && messageId == sentMessageId)
        {
            confirmPacketReceived = true;
        }
        
        // Auto-cleanup to prevent memory bloating
        if (processedMessageIds.Count > 65500)
        {
            processedMessageIds.Clear();
        }
        if (processedConfirmsIds.Count > 65500)
        {
            processedConfirmsIds.Clear();
        }
    }

    /**
     * @brief Starts a new thread to receive messages from the server
     * @param socket The socket to listen for incoming messages
     */
    private void StartReceiverThread(Socket socket)
    {
        new Thread(() =>
        {
            var buffer = new byte[65535]; // max UDP size
            EndPoint serverEndPoint = new IPEndPoint(IPAddress.Any, 0);

            try
            {
                while (true)
                {
                    int bytesReceived = socket.ReceiveFrom(buffer, ref serverEndPoint);

                    if (bytesReceived == 0) break;

                    byte[] message = buffer[..bytesReceived];

                    IPEndPoint sender = (IPEndPoint)serverEndPoint; 
                    
                    byte messageType = message[0];
                    ushort messageId = (ushort)((message[1] << 8) | message[2]);

                   
                    if (processedConfirmsIds.Contains(messageId) && messageType == (byte)MessageTypeEnum.CONFIRM)
                    {
                        return;
                    } 
                    ConfirmMessage(socket, message, sender);                 
                    if (processedMessageIds.Contains(messageId) && messageType != (byte)MessageTypeEnum.CONFIRM)
                    {
                        return;
                    }
                    ProcessUdpDatagram(socket, sender, message);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"ERROR: UDP Receiver failed: {ex.Message}");
            }
        }).Start();
    }

    /**
    * @brief Sends a BYE message to the server to terminate the connection
    */
    private void Bye(Socket socket){
        byte[] header = CreateHeader(MessageTypeEnum.BYE,[DISPLAY_NAME]);
        hasInitializedTermination = true;
        SendMessage(socket,header);
    }

    /**
     * @brief Makes graceful shutdown on CTRL + C
     * @param socket The socket to be closed on shutdown
    */
    private void SetupGracefulShutdown(Socket socket)
    {
        Console.CancelKeyPress += (sender, e) =>
        {
            if (hasInitializedTermination) return;
            hasInitializedTermination = true;
            e.Cancel = true; 
            Bye(socket);
        };
    }

    /**
     * @brief Function that reads first null terminated string from byte array
     * @param data The byte array to read from
     * @param pos The position to start reading from
     */
    static string? ReadNullTerminatedAsciiString(byte[] data, ref int pos)
    {
        if (pos >= data.Length)
            return null;

        int start = pos;
        while (pos < data.Length && data[pos] != 0) pos++;

        if (pos >= data.Length)
            return null;

        string result = Encoding.ASCII.GetString(data, start, pos - start);
        pos++; // skip null terminator
        return result;
    }

    /**
     * @brief Processes the received UDP datagram
     * @param socket used for communication
     * @param serverEndPoint The endpoint of the server
     * @param message The received message
     */
    private void ProcessUdpDatagram(Socket socket,IPEndPoint serverEndPoint, byte[] message)
    {

        byte type = message[0];

        if (message.Length < 3)
        {
            Console.WriteLine("ERROR: Datagram too short to contain header.");
            SendErrorMessage(socket, serverEndPoint, "Datagram too short to contain header.");
            return;
        }
        
        if (type != (byte)MessageTypeEnum.PING && type != (byte)MessageTypeEnum.CONFIRM)
        {
            ushort messageId = (ushort)((message[1] << 8) | message[2]);
            processedMessageIds.Add(messageId);
        }

        switch (type)
        {
            case (byte)MessageTypeEnum.REPLY: 
            {
                byte result = message[3];
                int pos = 6;
                string? messageContent = ReadNullTerminatedAsciiString(message, ref pos);
                bool isMessageContentValid = DataValidator.CheckMessageContent(messageContent);
                
                if (!isMessageContentValid)
                {
                    Console.WriteLine("ERROR: Invalid message content");
                    SendErrorMessage(socket, serverEndPoint, "Invalid message content");
                    break;
                }

                if (result == 1 && isAuthMessage)
                {
                    isInOpenState = true;
                    isAuthMessage = false;
                }

                if (result == 0 && isAuthMessage)
                {
                    USERNAME = "unknown";
                    DISPLAY_NAME = "unknown";
                    isAuthMessage = false;
                }

                Console.WriteLine(result == 1 ? $"Action Success: {messageContent}" : $"Action Failure: {messageContent}");
                break;
            }

            case (byte)MessageTypeEnum.MSG:
            {
                int pos = 3;
                string? displayName = ReadNullTerminatedAsciiString(message, ref pos);
                bool isDisplayNameValid = DataValidator.CheckDisplayName(displayName);
                string? content = ReadNullTerminatedAsciiString(message, ref pos);
                bool isContentValid = DataValidator.CheckMessageContent(content);

                if (isDisplayNameValid && isContentValid)
                {
                    Console.WriteLine($"{displayName}: {content}");
                }
                else
                {
                    Console.WriteLine("ERROR: Invalid display name or content");
                    SendErrorMessage(socket, serverEndPoint, "Invalid display name or content");
                }
                break;
            }

            case (byte)MessageTypeEnum.ERROR: 
            {
                int pos = 3;
                string? displayName = ReadNullTerminatedAsciiString(message, ref pos);
                string? errorMessage = ReadNullTerminatedAsciiString(message, ref pos);

                bool isDisplayNameValid = DataValidator.CheckDisplayName(displayName);
                bool isErrorMessageValid = DataValidator.CheckMessageContent(errorMessage);                

                if (!isDisplayNameValid || !isErrorMessageValid)
                {
                    Console.WriteLine("ERROR: Invalid display name or error message");
                    SendErrorMessage(socket, serverEndPoint, "Invalid display name or error message");
                    break;
                }

                Console.WriteLine($"ERROR FROM {displayName}: {errorMessage}");
                break;
            }

            case (byte)MessageTypeEnum.BYE:
            {
                Environment.Exit((int)ErrorCodes.OK);
                break;
            }

            // Nothing to do for ping and confirm, since it is handled earlier
            case (byte)MessageTypeEnum.PING: 
                break;

            case (byte)MessageTypeEnum.CONFIRM:
                break;

            default:
                Console.WriteLine($"ERROR: Unknown UDP message type: 0x{type:X2}");
                SendErrorMessage(socket, serverEndPoint, "Unknown message type.");
                break;
        }
    }

    /**
     * @brief Main function for the UDP client
     */
    public void Chat()
    {
        Socket socket = new(AddressFamily.InterNetwork,SocketType.Dgram, ProtocolType.Udp);
        try
        {
            IPAddress srcIp = options.Dev ? IPAddress.Parse(InternetClient.GetIPv4FromInterface("tun0")): IPAddress.Any;
            socket.Bind(new IPEndPoint(srcIp, 0));

        }
        catch (Exception)
        {
            Console.Error.WriteLine("ERROR: Failed to bind socket to source IP");
            Environment.Exit((int)ErrorCodes.NoValidIpAddressFound);
        }
        // DEFAULT_SERVER_PORT = options.Port;

        StartReceiverThread(socket);
        SetupGracefulShutdown(socket); 

        while (isRunning)
        {
            string? input = Console.ReadLine(); 

            if (input == null){
                Bye(socket);
                return;
            }

            if (string.IsNullOrWhiteSpace(input))
                continue;
            
            string[] parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            
            string command = parts[0];

            switch (command)
            {
                case "/auth":
                    if (isInOpenState) {
                        Console.WriteLine("ERROR: Client is already authenticated");
                        break;
                    }
                    if (parts.Length != 4)
                    {
                        Console.WriteLine("Usage: /auth <username> <secret> <displayname>");
                    }
                    else{
                        bool isUsernameValid = DataValidator.CheckUsername(parts[1]);
                        bool isSecretValid = DataValidator.CheckSecret(parts[2]);
                        bool isDisplayNameValid = DataValidator.CheckDisplayName(parts[3]);

                        if (!isUsernameValid || !isSecretValid || !isDisplayNameValid)
                        {
                            Console.WriteLine("ERROR: Invalid username, secret or display name");
                            break;
                        }
                        
                        USERNAME = parts[1];
                        string auth_secret = options.Dev ? "1fc7fef8-2a8c-4d85-9910-af5ea7efa7fd" : parts[2];
                        DISPLAY_NAME = parts[3];

                        byte[] header = CreateHeader(MessageTypeEnum.AUTH, [USERNAME,DISPLAY_NAME, auth_secret]);
                        isAuthMessage = true;
                        SendMessage(socket,header);
                    }
                   
                    break;

                case "/help":
                    Console.WriteLine("Available commands:");
                    Console.WriteLine("/auth <username> <secret> <displayname>");
                    Console.WriteLine("/join <channelId>");
                    Console.WriteLine("/exit");
                    Console.WriteLine("/rename <displayname>");
                    break;

                case "/join":
                    if (!isInOpenState) {
                        Console.WriteLine("ERROR: Client is not in open state, please authenticate yourself");
                        break;
                    }
                    if (parts.Length != 2)
                    {
                        Console.WriteLine("Usage: /join <channelId>");
                        break;
                    }
                    else{
                        string channelId = parts[1];
                        bool isChannelIdValid = DataValidator.CheckChannelID(channelId);
                        if (!isChannelIdValid)
                        {
                            Console.WriteLine("ERROR: Invalid channel ID");
                            break;
                        }

                        byte[] header = CreateHeader(MessageTypeEnum.JOIN,[options.Dev ? $"discord.{channelId}" : channelId,DISPLAY_NAME]);
                        SendMessage(socket,header);
                    }

                    break;
                
                case "/exit":
                    Bye(socket);
                    break;
                
                case "/rename":
                    if (parts.Length != 2)
                    {
                        Console.WriteLine("Usage: /rename <displayname>");
                    }
                    else{
                        bool isDisplayNameValid = DataValidator.CheckDisplayName(parts[1]);
                        if (!isDisplayNameValid)
                        {
                            Console.WriteLine("ERROR: Invalid display name");
                            break;
                        }
                        DISPLAY_NAME = parts[1];
                    }                    
                    break;

                default:
                   
                    if (!isInOpenState) {
                        Console.WriteLine("ERROR: Client is not in open state, please authenticate yourself");
                        break;
                    }
                    if (command.StartsWith('/'))
                    {
                        Console.WriteLine($"ERROR: Unknown command: {command}");
                        break;
                    }
                    else{
                        string message = string.Join(" ", parts);
                        byte[] header = CreateHeader(MessageTypeEnum.MSG,[DISPLAY_NAME, FormatMessage(message)]);
                        SendMessage(socket, header);
                    }
                    break; 

            }
        }
    }
}
