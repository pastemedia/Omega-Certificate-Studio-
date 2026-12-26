from PIL import Image
from ctypes import CDLL,c_void_p as P,c_uint as U,c_char_p as S,c_ulong as L,c_int as I
z=CDLL("libzbar.so.0")
def api(name,result,*args):
 f=getattr(z,"zbar_"+name);f.restype=result;f.argtypes=args;return f
scanner=api("image_scanner_create",P)()
api("image_scanner_set_config",I,P,I,I,I)(scanner,0,0,1)
for name,expected in [('serial','CS-00001'),('url','https://example.org/verify/CS-00001'),('local','ꯃꯤꯡ কলম')]:
 im=Image.open(name+'.png').convert('L')
 p=api('image_create',P)()
 api('image_set_format',None,P,L)(p,int.from_bytes(b'Y800','little'))
 api('image_set_size',None,P,U,U)(p,*im.size)
 pixels=im.tobytes()
 api('image_set_data',None,P,S,L,P)(p,pixels,len(pixels),None)
 result=api('scan_image',I,P,P)(scanner,p)
 symbol=api('image_first_symbol',P,P)(p)
 msg=api('symbol_get_data',S,P)(symbol).decode('utf8','replace') if symbol else None
 print('QR',name,msg==expected,msg)
 assert msg==expected
 api('image_destroy',None,P)(p)
api('image_scanner_destroy',None,P)(scanner)
