/* A GTK 3 input module that only watches: it tells the shell when a text box is picked, so the on-screen keyboard can open after a click.
   Typing itself goes through GTK's own simple handling. */
#include <gtk/gtk.h>
#include <gtk/gtkimmodule.h>
#include <string.h>
#include <sys/socket.h>
#include <sys/un.h>
#include <unistd.h>
#include <fcntl.h>
typedef struct { GtkIMContextSimple parent; } SwIm; typedef struct { GtkIMContextSimpleClass parent; } SwImClass;
static GType sw_type; static GtkIMContextClass *up;
static void tell(char c){ static int s=-1; struct sockaddr_un a={.sun_family=AF_UNIX}; const char*d=g_getenv("XDG_RUNTIME_DIR"); if(!d)return; if(s<0)s=socket(AF_UNIX,SOCK_DGRAM|SOCK_CLOEXEC|SOCK_NONBLOCK,0); g_snprintf(a.sun_path,sizeof a.sun_path,"%s/switcher-text.sock",d); if(sendto(s,&c,1,MSG_NOSIGNAL,(struct sockaddr*)&a,sizeof a)<0){} }
static void in(GtkIMContext*c){tell('1');if(up->focus_in)up->focus_in(c);} static void out(GtkIMContext*c){tell('0');if(up->focus_out)up->focus_out(c);}
static void cls(SwImClass*k){up=g_type_class_peek_parent(k);GTK_IM_CONTEXT_CLASS(k)->focus_in=in;GTK_IM_CONTEXT_CLASS(k)->focus_out=out;}
static const GtkIMContextInfo info={"switcher","Switcher OS","gtk30","","*"}; static const GtkIMContextInfo*list[]={&info};
G_MODULE_EXPORT void im_module_init(GTypeModule*m){const GTypeInfo t={sizeof(SwImClass),NULL,NULL,(GClassInitFunc)cls,NULL,NULL,sizeof(SwIm),0,NULL,NULL};sw_type=g_type_module_register_type(m,GTK_TYPE_IM_CONTEXT_SIMPLE,"SwitcherIm",&t,0);}
G_MODULE_EXPORT void im_module_exit(void){} G_MODULE_EXPORT void im_module_list(const GtkIMContextInfo***c,int*n){*c=list;*n=1;}
G_MODULE_EXPORT GtkIMContext*im_module_create(const gchar*id){return strcmp(id,"switcher")?NULL:g_object_new(sw_type,NULL);}
