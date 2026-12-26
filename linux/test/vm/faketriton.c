// A pretend 2026 Steam Controller for the virtual PC. Reads lines from stdin: "tap a 80", "hold home 900", "down home", "up home", "stick x y", "wait 500", "quit"
#include <linux/uhid.h>
#include <fcntl.h>
#include <poll.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>
static const unsigned char rd[]={0x06,0x00,0xff,0x09,0x01,0xa1,0x01,0x15,0x00,0x26,0xff,0x00,0x75,0x08,
 0x85,0x42,0x95,0x35,0x09,0x01,0x81,0x02, 0x85,0x80,0x95,0x09,0x09,0x01,0x91,0x02, 0x85,0x81,0x95,0x07,0x09,0x01,0x91,0x02, 0x85,0x01,0x95,0x3f,0x09,0x01,0xb1,0x02,0xc0};
static const char*names[]={"a","b","x","y","qam","r3","menu","r4","r5","rb","down","right","left","up","view","l3","home","l4","l5","lb"};
static int fd; static unsigned w; static short sx,sy; static unsigned char seq; static int feats,outs;
static long now(){struct timespec t;clock_gettime(CLOCK_MONOTONIC,&t);return t.tv_sec*1000+t.tv_nsec/1000000;}
static void put(struct uhid_event*e){if(write(fd,e,sizeof*e)<0)perror("uhid");}
static void drain(void){struct uhid_event e;struct pollfd p={fd,POLLIN,0};while(poll(&p,1,0)>0){if(read(fd,&e,sizeof e)<=0)return;
  if(e.type==UHID_SET_REPORT){struct uhid_event r={.type=UHID_SET_REPORT_REPLY};r.u.set_report_reply.id=e.u.set_report.id;put(&r);feats++;}
  else if(e.type==UHID_GET_REPORT){struct uhid_event r={.type=UHID_GET_REPORT_REPLY};r.u.get_report_reply.id=e.u.get_report.id;r.u.get_report_reply.err=5;put(&r);}
  else if(e.type==UHID_OUTPUT){outs++;printf("out %02x %02x %02x\n",e.u.output.data[0],e.u.output.data[1],e.u.output.data[2]);fflush(stdout);}}}
static void send1(void){struct uhid_event e={.type=UHID_INPUT2};unsigned char*d=e.u.input2.data;e.u.input2.size=54;d[0]=0x42;d[1]=seq++;memcpy(d+2,&w,4);memcpy(d+10,&sx,2);memcpy(d+12,&sy,2);put(&e);}
static void run(long ms){long t=now()+ms;do{drain();send1();usleep(8000);}while(now()<t);}
int main(void){fd=open("/dev/uhid",O_RDWR|O_CLOEXEC);if(fd<0){perror("open");return 1;}
 struct uhid_event e={.type=UHID_CREATE2};strcpy((char*)e.u.create2.name,"Valve Software Steam Controller");strcpy((char*)e.u.create2.uniq,"TEST0001");memcpy(e.u.create2.rd_data,rd,sizeof rd);e.u.create2.rd_size=sizeof rd;e.u.create2.bus=3;e.u.create2.vendor=0x28de;e.u.create2.product=0x1302;put(&e);
 setvbuf(stdin,0,_IONBF,0);char l[256];struct pollfd p={0,POLLIN,0};
 for(;;){if(poll(&p,1,0)>0){if(!fgets(l,sizeof l,stdin))break;char c[32]="",a[32]="";int n=80,m=0;sscanf(l,"%31s %31s %d",c,a,&n);
   if(!strcmp(c,"quit"))break;if(!strcmp(c,"wait"))run(atoi(a));if(!strcmp(c,"stick")){sscanf(l,"%*s %d %d",&n,&m);sx=n;sy=m;}
   if(!strcmp(c,"stat")){printf("features %d outputs %d\n",feats,outs);fflush(stdout);}
   if(!strcmp(c,"down")||!strcmp(c,"up")){for(int i=0;i<20;i++)if(!strcmp(a,names[i])){if(*c=='d')w|=1u<<i;else w&=~(1u<<i);}run(n);}
   if(!strcmp(c,"tap")||!strcmp(c,"hold")){for(int i=0;i<20;i++)if(!strcmp(a,names[i]))w=1u<<i;run(n);w=0;run(150);}}
  else run(8);}
 e.type=UHID_DESTROY;put(&e);return 0;}
