using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Pebble.Prototype
{
    [Serializable]
    public sealed class Stroke
    {
        public string id;
        public Color color;
        /// <summary>Line width as a fraction of the canvas width.</summary>
        public float width;
        /// <summary>Points in canvas units: x and y both divided by the canvas width (a fill has one: where it was tapped).</summary>
        public List<Vector2> points = new List<Vector2>();
        /// <summary><see cref="DrawTool"/>: 0 pencil (also older strokes), 1 eraser, 2 paint-bucket fill.</summary>
        public int tool;
        /// <summary>The canvas's height over its width when it was drawn (fills need the canvas's edges).</summary>
        public float aspect;
    }

    /// <summary>One newline-delimited JSON message between the phone (host) and the slate (client).</summary>
    [Serializable]
    public sealed class NetMsg
    {
        public string t;
        public int seq;
        public string board;
        public float fade;
        /// <summary>How the board was reached (<see cref="ScreenTransition"/>).</summary>
        public int nav;
        public int tap = -1;
        public string[] keys;
        public string[] vals;
        public float timerLeft;
        public float timerTotal;
        public bool timerOn;
        public Stroke stroke;
        public Stroke[] strokes;
        public string id;
        public string arg;
        /// <summary>Battery level 0..1 in a slate's "hello" (-1 when unknown).</summary>
        public float battery = -1f;
    }

    /// <summary>
    /// Minimal TCP link. The phone hosts on <see cref="Port"/>; the slate keeps trying to reach it and reconnects on its own.
    /// Socket work happens on background threads; <see cref="Pump"/> hands events to the main thread.
    /// </summary>
    public sealed class PebbleNet : IDisposable
    {
        public const int Port = 47147;

        public sealed class Peer
        {
            internal TcpClient Client;
            internal NetworkStream Stream;
            internal readonly object WriteLock = new object();
            internal volatile bool Open = true;
            /// <summary>Remote address.</summary>
            public string Name;
            /// <summary>What a slate reports about itself in its "hello" (main thread only).</summary>
            public string Id;
            public string Device;
            public float Battery = -1f;
        }

        enum Kind { Joined, Left, Message }

        struct Event
        {
            public Kind Kind;
            public Peer Peer;
            public string Text;
        }

        readonly ConcurrentQueue<Event> events = new ConcurrentQueue<Event>();
        readonly List<Peer> peers = new List<Peer>();
        TcpListener listener;
        volatile bool running;

        public bool IsHost { get; private set; }
        public string HostAddress { get; private set; }
        public string LastError { get; private set; }

        public int PeerCount
        {
            get { lock (peers) return peers.Count; }
        }

        public bool Connected => PeerCount > 0;

        public static PebbleNet Host(int port = Port)
        {
            var n = new PebbleNet { IsHost = true };
            n.StartHost(port);
            return n;
        }

        public static PebbleNet Join(string address, int port = Port)
        {
            var n = new PebbleNet { IsHost = false, HostAddress = address };
            n.StartClient(address, port);
            return n;
        }

        void StartHost(int port)
        {
            running = true;
            try
            {
                listener = new TcpListener(IPAddress.Any, port);
                listener.Start();
            }
            catch (Exception e)
            {
                LastError = e.Message;
                running = false;
                return;
            }
            var accept = new Thread(() =>
            {
                while (running)
                {
                    try { Attach(listener.AcceptTcpClient()); }
                    catch (Exception e)
                    {
                        if (!running) break;
                        LastError = e.Message;
                        Thread.Sleep(250);
                    }
                }
            }) { IsBackground = true, Name = "pebble-accept" };
            accept.Start();
        }

        void StartClient(string address, int port)
        {
            running = true;
            var connect = new Thread(() =>
            {
                while (running)
                {
                    if (PeerCount == 0)
                    {
                        TcpClient c = null;
                        try
                        {
                            c = new TcpClient();
                            var ar = c.BeginConnect(address, port, null, null);
                            if (ar.AsyncWaitHandle.WaitOne(2000) && c.Connected)
                            {
                                c.EndConnect(ar);
                                LastError = null;
                                Attach(c);
                            }
                            else
                            {
                                LastError = "no answer from " + address;
                                c.Close();
                            }
                        }
                        catch (Exception e)
                        {
                            LastError = e.Message;
                            try { c?.Close(); } catch (Exception) { }
                        }
                    }
                    Thread.Sleep(1000);
                }
            }) { IsBackground = true, Name = "pebble-connect" };
            connect.Start();
        }

        void Attach(TcpClient c)
        {
            if (!running)
            {
                c.Close();
                return;
            }
            c.NoDelay = true;
            c.SendTimeout = 3000;
            var peer = new Peer
            {
                Client = c,
                Stream = c.GetStream(),
                Name = (c.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString()
            };
            lock (peers) peers.Add(peer);
            events.Enqueue(new Event { Kind = Kind.Joined, Peer = peer });
            new Thread(() => Read(peer)) { IsBackground = true, Name = "pebble-read" }.Start();
        }

        void Read(Peer peer)
        {
            try
            {
                var reader = new StreamReader(peer.Stream, new UTF8Encoding(false));
                string line;
                while (running && peer.Open && (line = reader.ReadLine()) != null)
                    if (line.Length > 0) events.Enqueue(new Event { Kind = Kind.Message, Peer = peer, Text = line });
            }
            catch (Exception) { }
            Drop(peer);
        }

        void Drop(Peer peer)
        {
            bool removed;
            lock (peers) removed = peers.Remove(peer);
            peer.Open = false;
            try { peer.Client.Close(); } catch (Exception) { }
            if (removed) events.Enqueue(new Event { Kind = Kind.Left, Peer = peer });
        }

        public void Send(Peer peer, string line)
        {
            if (peer == null || !peer.Open) return;
            var bytes = Encoding.UTF8.GetBytes(line + "\n");
            try
            {
                lock (peer.WriteLock) peer.Stream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception)
            {
                Drop(peer);
            }
        }

        /// <summary>The connected peers, oldest first.</summary>
        public Peer[] PeerList()
        {
            lock (peers) return peers.ToArray();
        }

        public void Broadcast(string line)
        {
            Peer[] list;
            lock (peers) list = peers.ToArray();
            foreach (var p in list) Send(p, line);
        }

        /// <summary>Main thread: deliver connection events and messages received since the last call.</summary>
        public void Pump(Action<Peer> joined, Action<Peer> left, Action<Peer, string> message)
        {
            while (events.TryDequeue(out var e))
            {
                switch (e.Kind)
                {
                    case Kind.Joined: joined?.Invoke(e.Peer); break;
                    case Kind.Left: left?.Invoke(e.Peer); break;
                    default: message?.Invoke(e.Peer, e.Text); break;
                }
            }
        }

        public void Dispose()
        {
            running = false;
            try { listener?.Stop(); } catch (Exception) { }
            Peer[] list;
            lock (peers)
            {
                list = peers.ToArray();
                peers.Clear();
            }
            foreach (var p in list)
            {
                p.Open = false;
                try { p.Client.Close(); } catch (Exception) { }
            }
        }

        /// <summary>This device's IPv4 addresses, for the wizard panel.</summary>
        public static string LocalAddresses()
        {
            var list = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        var a = ua.Address;
                        if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) list.Add(a.ToString());
                    }
                }
            }
            catch (Exception) { }
            if (list.Count == 0)
            {
                try
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        s.Connect("10.255.255.255", 9);
                        if (s.LocalEndPoint is IPEndPoint ep) list.Add(ep.Address.ToString());
                    }
                }
                catch (Exception) { }
            }
            return list.Count > 0 ? string.Join(", ", list) : "unknown";
        }
    }
}
