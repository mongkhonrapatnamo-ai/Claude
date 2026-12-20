# Mewander · ชื่อและโลโก้

**Mewander** มาจาก mew (เสียงเหมียว) กับ wander (เดินเล่น) เป็นชื่อของส่วนแมวเดินเล่นบนจอคอม ตั้งเมื่อ 20 ธ.ค. 2026
- ก่อนตั้งได้ค้นในเว็บแล้ว ไม่เจอแอปที่ใช้ชื่อนี้
- ยังไม่ได้ตรวจเครื่องหมายการค้า ก่อนเปิดตัวจริงควรค้นใน Microsoft Store และ Steam และเช็กชื่อโดเมนอีกครั้ง

**ภาษา:** ใช้ภาษาอังกฤษเป็นหลัก ส่วนภาษาไทยเป็นตัวเลือก
- คำโปรย: **A cat that wanders your screen** (ไทย: แมวเดินเล่นบนจอคอม)
- ไฟล์ที่ลงท้าย `-th` คือฉบับคำไทย

![แผ่นรวมโลโก้](mewander-brand.png)

## ไฟล์

| ไฟล์ | ใช้ทำอะไร |
|---|---|
| `mewander.ico` | ไอคอน Windows มี 7 ขนาดในไฟล์เดียว (16, 24, 32, 48, 64, 128, 256) |
| `mewander-icon-<ขนาด>.png` | ไอคอน PNG ขนาด 16–1024 |
| `mewander-logo.png` | ไอคอน ชื่อ และ "A cat that wanders your screen" สำหรับพื้นสว่าง (พื้นหลังโปร่งใส) |
| `mewander-logo-dark.png` | แบบเดียวกัน สำหรับพื้นเข้ม |
| `mewander-logo-stacked.png` | แบบเรียงบนลงล่าง สำหรับพื้นที่สี่เหลี่ยมจัตุรัส |
| `mewander-logo-th.png`, `mewander-logo-dark-th.png`, `mewander-logo-stacked-th.png` | สามไฟล์ข้างบน ฉบับคำไทย "แมวเดินเล่นบนจอคอม" |
| `mewander-wordmark.png` | ตัวหนังสือ Mewander อย่างเดียว (ใช้ได้ทั้งสองภาษา) |
| `mewander-brand.png` | แผ่นรวมไว้ดู: ทุกขนาด สี และฟอนต์ |
| `mewander-promo.mp4` | คลิปโปรโมทภาษาอังกฤษ แนวตั้ง 1080×1920 ยาว 32.8 วินาที มีเพลงและเสียงประกอบ |
| `mewander-promo-th.mp4` | คลิปเดียวกัน ภาษาไทย |
| `mewander-promo-cover.jpg`, `mewander-promo-cover-th.jpg` | ภาพปกคลิปโปรโมท อังกฤษและไทย |

ตอนท้ายของคลิปโปรโมทมีบรรทัดเล็ก "Cats drawn with the help of AI" (ไทย: "วาดแมวโดยใช้ AI ช่วย") บอกว่าใช้ AI ทำ

## ไอคอน

แมวส้มลายสลิด (สีชาเย็น) โผล่หัวและวางอุ้งเท้าบนขอบหน้าต่าง บนพื้นสีฟ้าอมเขียว วาดเป็นพิกเซลอาร์ตทีละจุด
- มี 3 แบบตามขนาดตาราง:
  - 32×32 ใช้กับขนาด 32 ขึ้นไป
  - 24×24 ใช้กับขนาด 24 และ 48
  - 16×16 มีแค่หัวแมว ไม่มีหน้าต่าง จะได้เห็นชัดในถาด
- ใช้ขนาดตรงตามไฟล์ ถ้าต้องขยายให้ขยายทีละเท่าตัวแบบ nearest neighbor (ใน WPF: `RenderOptions.BitmapScalingMode="NearestNeighbor"`) ห้ามยืดหรือทำให้เบลอ
- ไอคอนนี้ใช้กับส่วนแมวเท่านั้น **ไม่ใช่ไอคอนของ Aura Desk** (ไอคอนแอป Aura Desk ยังไม่ได้เลือก)

## สีและฟอนต์

| ชื่อ | ค่าสี | ใช้กับ |
|---|---|---|
| ส้มชาเย็น (Cha Yen orange) | `#E87830` | คำว่า "Mew", จุดเด่น |
| ฟ้าอมเขียว (Teal) | `#3AB0A8` → `#1E6E76` | พื้นไอคอน (ไล่สีบนลงล่าง), ปุ่ม |
| น้ำตาลเข้ม (Dark brown) | `#3B261E` | เส้นขอบ, คำว่า "ander", หัวข้อ |
| ครีม (Cream) | `#FFFAF2` | พื้นหลัง |
| น้ำตาลอ่อน (Soft brown) | `#8A6A55` | บรรทัดรอง |

ฟอนต์ทั้งสองตัวใช้ฟรีภายใต้ SIL Open Font License จาก [google/fonts](https://github.com/google/fonts):
- **Fredoka:**
  - น้ำหนัก 600 สำหรับคำว่า Mewander และหัวข้อภาษาอังกฤษ
  - น้ำหนัก 500 สำหรับบรรทัดรองภาษาอังกฤษ
- **Mitr** Medium / SemiBold สำหรับภาษาไทยในโลโก้และคลิป

ฟอนต์ใช้แค่ตอนวาดภาพ:
- ไม่ได้เก็บไว้ใน repo
- โปรแกรมไม่ต้องติดตั้งฟอนต์ เพราะโลโก้เป็นไฟล์ภาพสำเร็จแล้ว

## ทำใหม่

เริ่มจาก `cat-pet/engine` และโหลดฟอนต์ 3 ไฟล์ไว้ในโฟลเดอร์ `fonts` ก่อน:
- `ofl/fredoka/Fredoka[wdth,wght].ttf`
- `ofl/mitr/Mitr-Medium.ttf`
- `ofl/mitr/Mitr-SemiBold.ttf`

```bash
python3 -I tools/brand/make_logo.py fonts ../../design/brand      # โลโก้ทั้งอังกฤษและ -th
# คลิปโปรโมท: ต้องมีโฟลเดอร์ colors (จาก --colors ... all) และ reel (จาก --reel และ --eat) ตามที่ tools/reel/make_reel.py บอกไว้
# ภาษาของชื่อสีบนจอมาจากโฟลเดอร์ colors จึงต้องทำ colors ด้วย CATPET_LANG เดียวกับคลิป
CATPET_LANG=en dotnet run --project tools/CatPet.Snapshots -- --colors colors-en ../../design/cat/packs/moji-ai.auracat all
CATPET_LANG=th dotnet run --project tools/CatPet.Snapshots -- --colors colors-th ../../design/cat/packs/moji-ai.auracat all
python3 -I tools/reel/make_promo.py colors-en reel ../../design/brand fonts promo.mp4 promo-cover.jpg
CATPET_LANG=th python3 -I tools/reel/make_promo.py colors-th reel ../../design/brand fonts promo-th.mp4 promo-cover-th.jpg
# รูปโปรโมทจากฉากจบ (ไม่ทำคลิป): poster.png 1080x1920 สำหรับ Story/ปก Reel และ poster-4x5.png 1080x1350 สำหรับโพสต์ฟีด
# ใส่ HANDLE=@ชื่อบัญชี ถ้าอยากให้มีชื่อบัญชีในรูป
POSTER=poster python3 -I tools/reel/make_promo.py colors-en reel ../../design/brand fonts x.mp4 x.jpg
```

## ชื่อแมว

ชื่อแมวเป็นชื่อเครื่องดื่มและขนมไทย สะกดด้วยอักษรอังกฤษ ถ้าเลือกภาษาไทยจะเป็นอักษรไทย

| สีขน | อังกฤษ | ไทย |
|---|---|---|
| ส้ม (แมวตัวแรก) | **Cha Yen** | ชาเย็น |
| ขาว (แมวตัวที่สอง) | **Kati** | กะทิ |
| ดำ | **Oliang** | โอเลี้ยง |
| ชมพู | **Nom Yen** | นมเย็น |

ชื่อสำรองตอนสุ่ม (เรียงเหมือนกันทั้งสองภาษา อยู่ใน `CatProfile.Names`):

| อังกฤษ | ไทย |
|---|---|
| Anchan | อัญชัน |
| Thong Yod | ทองหยอด |
| Chao Kuay | เฉาก๊วย |
| Khao Niao | ข้าวเหนียว |
| Bai Toey | ใบเตย |
| Bua Loy | บัวลอย |
| Thong Yip | ทองหยิบ |
| Look Choob | ลูกชุบ |

ถ้าจะแปลงชื่อสำเร็จรูปข้ามภาษา ใช้ `CatProfile.NameIn(name, "en" หรือ "th")` ชื่อที่ผู้ใช้ตั้งเองจะไม่ถูกแปลง
