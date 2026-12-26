# Makes the PC app's icon and the page a phone opens from the QR code. Needs fonttools, brotli, cairosvg and Pillow.
import base64,subprocess,os,io
os.chdir(os.path.dirname(os.path.abspath(__file__)))
PC='../pc/LinkToSwitch/'
R='../phone/app/src/main/res/'
def font(n):
    subprocess.run(['pyftsubset',R+f'font/{n}.ttf','--unicodes=U+20-7E,U+B7,U+2019,U+2026','--flavor=woff2','--output-file=/tmp/x.woff2','--layout-features=kern'],check=True)
    return base64.b64encode(open('/tmp/x.woff2','rb').read()).decode()
v=open(R+'drawable/icon_front.xml').read()
import re
svg='<svg xmlns="http://www.w3.org/2000/svg" viewBox="16 16 76 76"><rect x="16" y="16" width="76" height="76" rx="17" fill="#1c5ce0"/>'
for m in re.finditer(r'<path (.*?)/>',v,re.S):
    a=dict(re.findall(r'android:(\w+)="([^"]*)"',m[1])); svg+=f'<path d="{a["pathData"]}" fill="{a.get("fillColor","none")}"'+(f' stroke="{a["strokeColor"]}" stroke-width="{a["strokeWidth"]}" stroke-linecap="round"' if 'strokeColor' in a else '')+'/>'
svg+='</svg>'; open('icon.svg','w').write(svg)
import cairosvg
from PIL import Image
im=Image.open(io.BytesIO(cairosvg.svg2png(bytestring=svg.encode(),output_width=1024))).convert('RGBA')
im.resize((256,256),Image.LANCZOS).save(PC+'app.ico',sizes=[(s,s) for s in (16,20,24,32,40,48,64,128,256)]); im.resize((256,256),Image.LANCZOS).save('/tmp/icon.png')
html=open('link.src.html').read().replace('@@REG@@',font('f_main_r')).replace('@@BOLD@@',font('f_main_b')).replace('@@HEAD@@',font('f_head_b')).replace('@@ICON@@','data:image/svg+xml;base64,'+base64.b64encode(svg.encode()).decode())
open(PC+'link.html','w').write(html); print(len(html))
