#!/usr/bin/env python3
"""Plain internet for the virtual PC where only a web proxy gets out: answers every name with the host's address and hands
the traffic to the proxy. The virtual PC needs no proxy settings, so its own name lookup is really tested.  internet.py <proxy port>"""
import re, socket, struct, sys, threading
PROXY = ("127.0.0.1", int(sys.argv[1])); HOST = "10.0.2.2"
def dns():
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); s.bind(("127.0.0.1", 53))
    while True:
        q, who = s.recvfrom(2048); i = 12
        while q[i]: i += q[i] + 1
        kind = struct.unpack(">H", q[i + 1:i + 3])[0]; ques = q[12:i + 5]; a = b""
        if kind == 1: a = b"\xc0\x0c" + struct.pack(">HHIH", 1, 1, 60, 4) + socket.inet_aton(HOST)
        s.sendto(q[:2] + b"\x81\x80" + struct.pack(">HHHH", 1, 1 if a else 0, 0, 0) + ques + a, who)
def name(d):
    """The server name in a TLS hello."""
    i = 43; i += 1 + d[i]; i += 2 + struct.unpack(">H", d[i:i + 2])[0]; i += 1 + d[i]; i += 2
    while i + 4 < len(d):
        t, n = struct.unpack(">HH", d[i:i + 4])
        if t == 0: return d[i + 9:i + 4 + n].decode()
        i += 4 + n
def pipe(a, b):
    try:
        while d := a.recv(65536): b.sendall(d)
    except OSError: pass
    for x in (a, b):
        try: x.shutdown(socket.SHUT_RDWR)
        except OSError: pass
def one(c, tls):
    try:
        d = c.recv(65536); p = socket.create_connection(PROXY)
        if tls:
            while len(d) < 5 + struct.unpack(">H", d[3:5])[0]: d += c.recv(65536)
            h = name(d); p.sendall(f"CONNECT {h}:443 HTTP/1.1\r\nHost: {h}:443\r\n\r\n".encode()); r = b""
            while b"\r\n\r\n" not in r:
                x = p.recv(4096)
                if not x: break
                r += x
            if b" 200" not in r.split(b"\r\n")[0]: print("refused", h, r[:60], flush=True); c.close(); return
            print("ok", h, flush=True)
        else:
            # the proxy takes no plain web traffic. Only NetworkManager's own check needs it, so it's answered here
            h = re.search(rb"(?i)host: *(\S+)", d)[1].decode(); print("http", h, flush=True); t = b"NetworkManager is online\n"
            if h == "ping.archlinux.org": c.sendall(b"HTTP/1.1 200 OK\r\nContent-Length: %d\r\nConnection: close\r\n\r\n" % len(t) + t)
            c.close(); p.close(); return
        p.sendall(d); threading.Thread(target=pipe, args=(p, c), daemon=True).start(); pipe(c, p)
    except Exception as e: print("failed", e, flush=True); c.close()
def web(port):
    s = socket.create_server(("127.0.0.1", port), backlog=64)
    while True: threading.Thread(target=one, args=(s.accept()[0], port == 443), daemon=True).start()
for f, a in ((dns, ()), (web, (80,)), (web, (443,))): threading.Thread(target=f, args=a, daemon=True).start()
threading.Event().wait()
