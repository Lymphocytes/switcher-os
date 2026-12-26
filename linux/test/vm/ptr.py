# ptr.py x y [click]: moves the virtual PC's own mouse (1920x1080)
import socket,json,sys,os,time
s=socket.socket(socket.AF_UNIX);s.connect(os.environ['VMDIR']+'/qmp2');f=s.makefile('rw');f.readline()
def q(c,a={}):f.write(json.dumps({"execute":c,"arguments":a})+'\n');f.flush();return f.readline()
q("qmp_capabilities");x,y=int(sys.argv[1]),int(sys.argv[2])
q("input-send-event",{"events":[{"type":"abs","data":{"axis":"x","value":x*32767//1920}},{"type":"abs","data":{"axis":"y","value":y*32767//1080}}]});time.sleep(.4)
if len(sys.argv)>3:
    for d in(True,False):q("input-send-event",{"events":[{"type":"btn","data":{"button":"left","down":d}}]});time.sleep(.15)
