using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using HomeAppliances;

namespace DeviceSimulator
{
    internal class Program
    {
        // Jedan "prozorcic" koji simulira SVE uredjaje iz HomeAppliances (Air Conditioner, LED light, Gate)
        // i slusa na njihovim UDP portovima.
        // Server salje komandu kao tekst:  "<Name>:<func>:<value>".
        // Uredjaj vraca povratnu poruku serveru sa istog porta.
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            Appliance seed = new Appliance();
            List<Appliance> appliances = seed.ListOfAppliances();

            // Socket po uredjaju (po portu)
            Dictionary<Socket, Appliance> sockToAppliance = new Dictionary<Socket, Appliance>();

            foreach (var a in appliances)
            {
                Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                s.Bind(new IPEndPoint(IPAddress.Any, a.Port));
                s.Blocking = false;
                sockToAppliance[s] = a;
            }

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("==================== PAMETNA KUĆA | UREĐAJI (UDP) ====================");
            Console.ResetColor();
            Console.WriteLine("Ovaj prozor simulira sve uređaje. Pokreni Server + Client u drugim prozorima.");
            Console.WriteLine();
            foreach (var a in appliances.OrderBy(x => x.Port))
            {
                Console.WriteLine($"[DEVICE] {a.Name} sluša na UDP portu {a.Port}");
            }
            Console.WriteLine();
            Console.WriteLine("Format komande od servera: <Name>:<funkcija>:<vrednost>");
            Console.WriteLine("Primer: LED light:intensity:70");
            Console.WriteLine();

            byte[] buffer = new byte[65507];

            while (true)
            {
                try
                {
                    List<Socket> read = sockToAppliance.Keys.ToList();
                    // 500ms timeout
                    Socket.Select(read, null, null, 500 * 1000);

                    foreach (var sock in read)
                    {
                        EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        int bytes = 0;
                        try
                        {
                            bytes = sock.ReceiveFrom(buffer, ref remote);
                        }
                        catch (SocketException ex)
                        {
                            if (ex.SocketErrorCode == SocketError.WouldBlock)
                                continue;
                            Console.WriteLine($"[ERR] {ex.SocketErrorCode}: {ex.Message}");
                            continue;
                        }

                        if (bytes <= 0) continue;

                        string msg = Encoding.UTF8.GetString(buffer, 0, bytes).Trim();
                        Appliance a = sockToAppliance[sock];

                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {a.Name} ({a.Port}) <- {remote} : {msg}");

                        if (string.Equals(msg, "Server is done with work.", StringComparison.OrdinalIgnoreCase))
                        {
                            // Server moze poslati ovu poruku kao kraj.
                            Console.WriteLine("[INFO] Server je završio rad. Uređaji nastavljaju da slušaju...");
                            continue;
                        }

                        string feedback = ProcessCommand(appliances, a, msg);
                        SendFeedback(sock, remote, feedback);

                        // Kratak prikaz stanja tog uredjaja
                        Console.WriteLine(a.GetState());
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[FATAL] {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        private static string ProcessCommand(List<Appliance> all, Appliance currentPortAppliance, string msg)
        {
            // Ocekivano: Name:func:value
            string[] parts = (msg ?? "").Split(':');
            if (parts.Length < 3)
                return $"Neispravna komanda: '{msg}'. Očekujem format Name:funkcija:vrednost.";

            string applianceName = parts[0];
            string func = parts[1];
            // vrednost moze da sadrzi ':' pa spajamo ostatak
            string val = string.Join(":", parts.Skip(2));

            Appliance target = all.FirstOrDefault(x => x.Name == applianceName);
            if (target == null)
                return $"Uređaj '{applianceName}' ne postoji.";

            // Ako je komanda stigla na pogrešan port, i dalje ćemo izvršiti, ali upozorimo.
            bool wrongPort = !ReferenceEquals(target, currentPortAppliance);

            target.AddCommand(func, val);

            if (wrongPort)
            {
                return $"(UPOZORENJE: komanda je stigla na port {currentPortAppliance.Port}, ali je ciljani uređaj '{target.Name}' na portu {target.Port}) {target.Name}: {func} = '{val}'";
            }

            return $"{target.Name}: {func} postavljeno na '{val}'.";
        }

        private static void SendFeedback(Socket sock, EndPoint remote, string msg)
        {
            try
            {
                byte[] fb = Encoding.UTF8.GetBytes(msg ?? "OK");
                sock.SendTo(fb, remote);
            }
            catch { }
        }
    }
}
