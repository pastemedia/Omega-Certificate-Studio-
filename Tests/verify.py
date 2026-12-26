import fitz,hashlib
from pathlib import Path
doc=fitz.open('batch.pdf')
assert len(doc)==1000
ids=set()
for i,page in enumerate(doc,1):
 assert abs(page.rect.width*25.4/72-297)<0.01 and abs(page.rect.height*25.4/72-210)<0.01
 images=page.get_images()
 assert len(images)==1
 data=doc.extract_image(images[0][0])['image']
 assert data==Path(f'fixtures/{i}.jpg').read_bytes(),i
 ids.add(hashlib.sha256(data).digest())
print('Exact page image matches in order',len(doc),'unique',len(ids))
assert len(ids)==1000
