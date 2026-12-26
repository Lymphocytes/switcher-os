#!/usr/bin/env python3
# Virtual PC helper.  vm.py start [iso|disk] [extra kernel text not supported]  |  sh "<command>" [timeout]  |  shot <file.png>  |  key <qemu key>  |  stop
import sys,os,socket,subprocess,time,json,re
D=os.environ.get('VMDIR','/tmp/vm'); os.makedirs(D,exist_ok=True); a=sys.argv[1:]
def mon(c):
    s=socket.socket(socket.AF_UNIX);s.connect(D+'/qmp');f=s.makefile('rw');f.readline()
    def q(x):
        f.write(json.dumps(x)+'\n');f.flush()
        while True:
            r=json.loads(f.readline())
            if 'return' in r or 'error' in r:return r
    q({"execute":"qmp_capabilities"});return q({"execute":"human-monitor-command","arguments":{"command-line":c}}).get('return')
if a[0]=='start':
    if not os.path.exists(D+'/disk.qcow2'):subprocess.run(['qemu-img','create','-q','-f','qcow2',D+'/disk.qcow2','40G'],check=True)
    if not os.path.exists(D+'/vars.fd'):subprocess.run(['cp','/usr/share/edk2/x64/OVMF_VARS.4m.fd',D+'/vars.fd'],check=True)
    c=['qemu-system-x86_64','-machine','q35','-accel','tcg,thread=multi,tb-size=1024','-cpu','max','-smp','4','-m',os.environ.get('MEM','6G'),'-nodefaults','-smbios','type=11,value=io.systemd.boot.kernel-cmdline-extra=console=ttyS0 console=tty0 '+os.environ.get('EXTRA',''),*(['-smbios','type=2,product='+os.environ['BOARD']] if os.environ.get('BOARD') else []),'-display','sdl,gl=on,show-cursor=off' if os.environ.get('GL') else 'none',
       '-drive','if=pflash,format=raw,readonly=on,file=/usr/share/edk2/x64/OVMF_CODE.4m.fd','-drive','if=pflash,format=raw,file='+D+'/vars.fd',
       '-device',('virtio-vga-gl' if os.environ.get('GL') else 'virtio-vga')+',xres='+os.environ.get('RES','1280,yres=720')+'','-device','qemu-xhci','-device','usb-tablet','-device','usb-kbd','-netdev','user,id=n','-device','virtio-net-pci,netdev=n',
       '-rtc','base='+os.environ.get('RTC','utc'),'-qmp','unix:'+D+'/qmp2,server=on,wait=off','-serial','unix:'+D+'/ser,server=on,wait=off,logfile='+D+'/ser.log','-qmp','unix:'+D+'/qmp,server=on,wait=off',
       '-drive','if=none,id=d,file='+D+'/'+os.environ.get('DISK','disk.qcow2')+',cache=unsafe','-device','virtio-blk-pci,drive=d,bootindex=%d'%(1 if a[1:]==['disk'] else 2),
       '-drive','if=none,id=t,format=raw,readonly=on,file='+D+'/tools.img','-device','virtio-blk-pci,drive=t']
    if a[1:]==['live']:   # the image's system, started directly with its text on the serial line
        o=re.search('archisosearchuuid=\\S+',open(D+'/k/loader/entries/01-switcher.conf').read())[0]
        c+=['-kernel',D+'/k/arch/boot/x86_64/vmlinuz-linux-cachyos','-initrd',D+'/k/arch/boot/x86_64/initramfs-linux-cachyos.img','-append','archisobasedir=arch '+o+' cow_spacesize=75% nowatchdog console=tty0 console=ttyS0 '+os.environ.get('EXTRA','')]
    if a[1:] in(['iso'],['live']):
        import glob;i=sorted(glob.glob(os.environ.get('ISODIR','/tmp/out')+'/*.iso'))[-1];c+=['-drive','if=none,id=u,format=raw,readonly=on,file='+i,'-device','usb-storage,drive=u,removable=on,bootindex=1']
    for n,f in enumerate(os.environ.get('USB','').split()):   # more USB sticks: USB="a.img b.img"
        c+=['-drive','if=none,id=x%d,format=raw,file=%s'%(n,f),'-device','usb-storage,drive=x%d'%n]
    subprocess.Popen(c,stdout=open(D+'/qemu.log','w'),stderr=subprocess.STDOUT,start_new_session=True)
elif a[0]=='shot':
    mon('screendump '+D+'/s.ppm');time.sleep(.5);subprocess.run(['magick',D+'/s.ppm',a[1]],check=True)
elif a[0]=='key':print(mon('sendkey '+a[1]))
elif a[0]=='mon':print(mon(a[1]))
elif a[0]=='stop':print(mon('quit'))
elif a[0]=='sh':
    s=socket.socket(socket.AF_UNIX);s.connect(D+'/ser');T=float(a[2]) if len(a)>2 else 60
    s.sendall(("\r"+a[1]+"; echo E'N'D$?\r").encode());b=b'';t=time.time();s.settimeout(.3)
    while time.time()-t<T:
        try:b+=s.recv(65536)
        except socket.timeout:pass
        if re.search(rb'END\d+',b.replace(b'\r',b'')):break
    print(re.sub(r'\x1b\[[0-9;?]*[a-zA-Z]|\x1b\][^\x07]*(\x07|\x1b\\\\)','',b.decode(errors='replace').replace('\r','')))
elif a[0]=='login':
    s=socket.socket(socket.AF_UNIX);s.connect(D+'/ser');s.settimeout(.5);b=b''
    def wait(p,t=20):
        global b
        e=time.time()+t
        while time.time()<e and not re.search(p,b):
            try:b+=s.recv(65536)
            except socket.timeout:pass
        r=re.search(p,b);b=b'';return r
    s.sendall(b'\r');wait(rb'login: ?$',15);s.sendall(b'player\r')
    if wait(rb'Password|[$] ')[0]==b'Password':s.sendall(b'\r');wait(rb'[$] ')
    s.sendall(b"sudo -k; sudo -s\r");m=wait(rb'assword|# ',8)
    if m and m[0]==b'assword':s.sendall(b'\r');wait(rb'# ')
    s.sendall(b"export PAGER=cat SYSTEMD_PAGER=cat PS1='# ' TERM=dumb; unset PROMPT_COMMAND; stty cols 200 -echo\r");time.sleep(1);print('in')
