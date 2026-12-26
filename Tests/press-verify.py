import fitz,re,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
from PIL import Image
from ctypes import CDLL,c_void_p as P,c_uint as U,c_char_p as S,c_ulong as L,c_int as I
z=CDLL("libzbar.so.0")
def api(name,result,*args):
 f=getattr(z,"zbar_"+name);f.restype=result;f.argtypes=args;return f
scanner=api("image_scanner_create",P)()
api("image_scanner_set_config",I,P,I,I,I)(scanner,0,0,1)
def decode(pix):
 p=api('image_create',P)()
 api('image_set_format',None,P,L)(p,int.from_bytes(b'Y800','little'))
 api('image_set_size',None,P,U,U)(p,pix.width,pix.height)
 pixels=pix.samples
 api('image_set_data',None,P,S,L,P)(p,pixels,len(pixels),None)
 api('scan_image',I,P,P)(scanner,p)
 symbol=api('image_first_symbol',P,P)(p)
 msg=api('symbol_get_data',S,P)(symbol).decode() if symbol else None
 api('image_destroy',None,P)(p)
 return msg
icc=Path('/usr/share/color/icc/ghostscript/default_cmyk.icc').read_bytes()
for kind in ['Vector','Cmyk','X1a','X4']:
 file='press/'+kind+'.pdf'
 subprocess.run(['gs','-q','-dSAFER','-dNOPAUSE','-dBATCH','-dPDFSTOPONERROR','-sDEVICE=nullpage',file],check=True)
 doc=fitz.open(file)
 assert len(doc)==2
 data=Path(file).read_bytes()
 assert b'/Separation /All' in data
 if kind!='Vector':
  assert b'/DeviceRGB' not in data
  assert b'/OutputIntents' in data
  assert any(doc.xref_stream(i)==icc for i in range(1,doc.xref_length()) if doc.xref_is_stream(i))
 if kind=='X1a':
  assert data.startswith(b'%PDF-1.3') and b'/GTS_PDFXConformance (PDF/X-1a:2001)' in data and b'/SMask' not in data
 if kind=='X4':
  assert data.startswith(b'%PDF-1.6') and b'/SMask' in data
  assert ET.fromstring(doc.get_xml_metadata()).find('.//{http://www.npes.org/pdfx/ns/id/}GTS_PDFXVersion').text=='PDF/X-4'
 names=['Maya Chen','Arun Singh','Sara Diaz','Jon Park','Avery Morgan','Meera Roy','Jo Young']
 for pn,page in enumerate(doc):
  pos=([1,3,5,7] if pn==0 else [2,4,6]) if kind=='Cmyk' else ([1,2,3,4] if pn==0 else [5,6,7])
  text=page.get_text()
  assert sorted(re.findall('CS-([0-9]+)',text))==[f'{v:05d}' for v in pos]
  assert all(names[v-1] in text for v in pos)
  assert len(page.get_images())==len(pos) and len(page.get_drawings())>80
  assert all(im[5]==('DeviceRGB' if kind=='Vector' else 'DeviceCMYK') for im in page.get_images())
  assert all(len(doc.extract_font(f[0])[-1])>10000 for f in page.get_fonts())
  for box,expected in [(page.mediabox,(350,250)),(page.trimbox,(318,218)),(page.bleedbox,(324,224))]:
   assert max(abs(a*25.4/72-b) for a,b in zip((box.width,box.height),expected))<.001
  for i,v in enumerate(pos):
   x=16+168*(i%2)+122;y=16+118*(i//2)+71
   # Actual horizontal pitch is 168 mm, vertical pitch 118 mm.
   clip=fitz.Rect(*[a*72/25.4 for a in (x,y,x+20,y+20)])
   pix=page.get_pixmap(matrix=fitz.Matrix(4,4),clip=clip,colorspace=fitz.csGRAY)
   assert decode(pix)==f'CS-{v:05d}',(kind,i,v)
 print('PASS',kind,'render, embedded font, page boxes, image spaces, extraction and seven QR reads')
api('image_scanner_destroy',None,P)(scanner)
