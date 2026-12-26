#!/usr/bin/env python3
"""Stands in for switcherd: passes lines from /tmp/ctl to the shell and logs what the shell says."""
import socket,os,threading,json,sys,time
S='/tmp/sock'
for f in(S,'/tmp/ctl'):
    if os.path.exists(f):os.unlink(f)
os.mkfifo('/tmp/ctl');s=socket.socket(socket.AF_UNIX);s.bind(S);s.listen(4);C=[];log=open('/tmp/mock.log','w')
kind=[sys.argv[1] if len(sys.argv)>1 else 'Steam Controller'];mode=['xbox']
def st():return 'status '+json.dumps({"mode":mode[0],"pads":[{"kind":kind[0],"name":kind[0],"conn":"Wireless","battery":90,"charging":False,"active":True}]})
def tell(l):
    for c in C[:]:
        try:c.send((l+'\n').encode())
        except OSError:C.remove(c)
def rd(c):
    b=b'';C.append(c);tell(st())
    while d:=c.recv(4096):
        b+=d
        while b'\n' in b:
            l,b=b.split(b'\n',1);l=l.decode();log.write(l+'\n');log.flush()
            if l.startswith('mode '):mode[0]=l[5:];tell(st())
            if l.startswith('job '):
                i=l.split()[1]
                if '"status"' in l:
                    for q in open('/tmp/bcstatus').read().splitlines():tell(f'job {i} {q}')
                    tell(f'jobend {i} 0');continue
                def run(i=i):
                    for n in range(0,101,20):tell(f'job {i} % {n} Copying files');tell(f'job {i} step {n}');time.sleep(.5)
                    tell(f'jobend {i} 0')
                threading.Thread(target=run,daemon=True).start()
def ctl():
    while 1:
        for l in open('/tmp/ctl'):
            l=l.rstrip('\n')
            if l.startswith('pad '):kind[0]=l[4:];tell(st())
            else:tell(l)
threading.Thread(target=ctl,daemon=True).start()
while 1:threading.Thread(target=rd,args=(s.accept()[0],),daemon=True).start()
