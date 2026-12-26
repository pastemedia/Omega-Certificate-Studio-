from fontTools.ttLib import TTFont
from PIL import Image,ImageDraw
from pathlib import Path
f=TTFont('/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf')
Path("widths.txt").write_text('\n'.join(str(f['hmtx'][f.getBestCmap()[n]][0]/f['head'].unitsPerEm) for n in range(32,127)))
for i in range(7):
 im=Image.new('RGB',(180,180),'#f8f6ef')
 draw=ImageDraw.Draw(im)
 draw.ellipse((3,3,177,177),outline='#b08636',width=5)
 draw.ellipse((16,16,164,164),fill=['#134554','#334078','#195244','#913B3B','#544786','#13686a','#9b603b'][i])
 draw.polygon([(90,38),(103,74),(142,74),(112,99),(124,139),(90,115),(56,139),(68,99),(38,74),(77,74)],fill='#f8e5ae')
 Path('patch%d.rgb'%i).write_bytes(im.tobytes())
 im.save(f'fixtures/{i+1}.jpg',quality=97)
