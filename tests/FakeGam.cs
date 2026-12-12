using System;
using System.Text;

// Local test fixture: no network, configuration, or Google Workspace access.
internal static class FakeGam
{
    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Missing fake command.");
            return 2;
        }

        switch (args[0])
        {
            case "echo-arguments":
                for (int i = 1; i < args.Length; i++)
                    Console.WriteLine("arg:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(args[i])));
                return 0;
            case "failed-export":
                Console.WriteLine("partial,output");
                Console.Error.WriteLine("Simulated GAM failure");
                return 23;
            case "successful-export":
                Console.WriteLine("id,value");
                Console.WriteLine("sample,17");
                Console.Error.WriteLine("Simulated GAM progress");
                return 0;
            default:
                Console.Error.WriteLine("Unexpected fake command.");
                return 3;
        }
    }
}
