/**
 * @file ArgumentParser.cs
 * @brief Class that handles argument parsing from CLI, using CommandLine library 
 * @author Dalibor Detko
 */
using CommandLine;


namespace ArgumentParserNamespace{
    // defined flags
    class Options
    {
        [Option('t', "transport",Required = false, HelpText = "Protocol: tcp or udp.")]
        public string Transport { get; set; } = "";

        [Option('s', "server", Required = false, HelpText = "Server address.")]
        public string Server { get; set; } = "";

        [Option('p', "port", Default = 4567, HelpText = "Server port.")]
        public int Port { get; set; }

        [Option('d', "timeout", Default = 250, HelpText = "UDP confirmation timeout in ms.")]
        public int Timeout { get; set; }

        [Option('r', "retries", Default = 3, HelpText = "Max UDP retries.")]
        public int Retries { get; set; }

        [Option('q',"dev", Default = false, Required = false, HelpText = "Enable dev mode.")]
        public bool Dev { get; set; }

        [Option('h', "help", HelpText = "Show help.")]

        public bool Help { get; set; }
    }

    class ArgumentParser
    {
        public static Options ParseArgs(string[] args)
        {
            var options = new Options();
            Parser.Default.ParseArguments<Options>(args)
                .WithParsed(o => options = o)
                .WithNotParsed(errors =>
                {
                    Console.WriteLine("ERROR: Failed to parse arguments.");
                    Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.WrongParsingArgument);
                });

            if (options.Help || args.Length == 0)
            {
                Console.WriteLine("Usage:");
                Console.WriteLine("  -t, --transport     Transport protocol: tcp or udp");
                Console.WriteLine("  -s, --server        Server address");
                Console.WriteLine("  -p, --port          Server port (default 4567)");
                Console.WriteLine("  -d, --timeout       UDP confirmation timeout (default 250 ms)");
                Console.WriteLine("  -r, --retries       Max UDP retries (default 3)");
                Console.WriteLine("  -q, --qdev           Enables dev mode");
                Console.WriteLine("  -h, --help          Show help");
                Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.OK);
            }    

            if (string.IsNullOrEmpty(options.Transport))
            {
                Console.WriteLine("ERROR: Transport protocol is required.");
                Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.WrongParsingArgument);
            }

            if (string.IsNullOrEmpty(options.Server))
            {
                Console.WriteLine("ERROR: Server address is required.");
                Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.WrongParsingArgument);
            }

            if (options.Port <= 0 || options.Port > 65535)
            {
                Console.WriteLine("ERROR: Invalid port number.");
                Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.WrongParsingArgument);
            }

            if (options.Timeout < 0)
            {
                Console.WriteLine("ERROR: Timeout must be a positive number.");
                Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.WrongParsingArgument);
            }

            if (options.Retries < 0)
            {
                Console.WriteLine("ERROR: Retries must be a positive number.");
                Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.WrongParsingArgument);
            }

            if (options.Transport != "tcp" && options.Transport != "udp")
            {
                Console.WriteLine("ERROR: Invalid transport protocol. Use tcp or udp.");
                Environment.Exit((int)ErrorCodesNamespace.ErrorCodes.WrongParsingArgument);
            }
            return options;
        }
    }
}
