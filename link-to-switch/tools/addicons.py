# Adds the call and pairing pictures (Phosphor Icons, MIT) to the project's own icon fonts.
import sys,json,re,copy
from fontTools.ttLib import TTFont
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.recordingPen import DecomposingRecordingPen
src,pack,out=sys.argv[1:4]
want={0xE717:'phone',0xE778:'phone-disconnect',0xE77E:'phone-incoming',0xE77D:'phone-outgoing',0xE77C:'phone-x',0xED14:'qr-code',0xE76E:'smiley',0xE723:'paperclip',0xE8C9:'speaker-high',0xEC05:'cell-signal-full',0xEC01:'cell-signal-low',0xEC03:'cell-signal-medium',0xE8F2:'chats-circle',0xF030:'hand-pointing'}
for ours,theirs in (('fill','fill'),('regular','regular'),('light','light'),('bold','bold')):
    a=TTFont(f'{src}/icons-{ours}.ttf')
    folder=f'{pack}/src/{theirs}'
    import glob
    b=TTFont(glob.glob(folder+'/*.ttf')[0])
    css=open(folder+'/style.css').read()
    ga,gb=a.getGlyphSet(),b.getGlyphSet(); cb=b.getBestCmap()
    s=a['head'].unitsPerEm/b['head'].unitsPerEm
    ref=a.getBestCmap()[0xE8EA]
    def code(n):
        suffix='' if theirs=='regular' else '-'+theirs
        m=re.search(r'\.ph'+suffix+r'\.ph-'+n+r':before\s*\{\s*content:\s*"\\([0-9a-f]+)"',css); return int(m.group(1),16)
    # line up with the picture both fonts have
    from fontTools.pens.boundsPen import BoundsPen
    pa,pb=BoundsPen(ga),BoundsPen(gb); ga[ref].draw(pa); gb[cb[code('device-mobile')]].draw(pb)
    k=(pa.bounds[3]-pa.bounds[1])/(pb.bounds[3]-pb.bounds[1]); dx=pa.bounds[0]-pb.bounds[0]*k; dy=pa.bounds[1]-pb.bounds[1]*k
    for cp,n in want.items():
        pen=TTGlyphPen(None); gb[cb[code(n)]].draw(TransformPen(pen,(k,0,0,k,dx,dy)))
        name='lts%04X'%cp; g=pen.glyph(); a['glyf'][name]=g; a['hmtx'][name]=(a['hmtx'][ref][0],0)
        g.recalcBounds(a['glyf']); a['hmtx'][name]=(a['hmtx'][ref][0],getattr(g,'xMin',0))
        for t in a['cmap'].tables:
            if t.isUnicode(): t.cmap[cp]=name
    if 'F000' : 
        for t in a['cmap'].tables:
            if t.isUnicode(): t.cmap.pop(0xF000,None)   # a company's logo: not needed here
    a.save(f'{out}/icons-{ours}.ttf'); print(ours,k)
