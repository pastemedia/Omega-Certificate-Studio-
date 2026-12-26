from PIL import Image, ImageDraw
from pathlib import Path
from openpyxl import Workbook
import datetime
out=Path('fixtures')
out.mkdir(exist_ok=True)
for i in range(1,1001):
    im=Image.new('RGB',(594,420),'white')
    d=ImageDraw.Draw(im)
    d.rectangle((8,8,585,411),outline='navy',width=2)
    d.text((70,180),f'Test recipient {i:04d} / CS-{i:05d}',fill='black')
    im.save(out/f'{i}.jpg',quality=96)
Image.new('RGB',(3000,2400),'white').save(out/'scan.bmp')
wb=Workbook()
s=wb.active
s.append(['FullName','Course','Date','Identifier','Unused'])
s.append(['ꯃꯤꯡ','কলম',datetime.date(2026,7,9),'000012','internal-only'])
s['C2'].number_format='dd mmmm yyyy'
s.append(['Name, Second','Art',datetime.date(2026,7,10),7,'internal-only'])
s['D3'].number_format='000000'
s.row_dimensions[3].hidden=True
wb.save(out/'roster.xlsx')
