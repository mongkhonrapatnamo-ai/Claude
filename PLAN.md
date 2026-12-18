# แผนงาน: จัดระบบ AI tools + หน้า Desktop ใหม่

อัปเดต: 18 ธ.ค. 2026 · สถานะ: **วางแผน** (ยังไม่ได้เชื่อมคอม จึงยังไม่ได้ลงมือทำอะไรบนเครื่อง)

---

## 0. ข้อมูลที่ยังต้องการก่อนเริ่ม

| # | ต้องการ | ทำไม |
|---|---|---|
| 1 | ✅ ได้ลิงก์ IG แล้ว 35 ลิงก์ (ไม่ซ้ำกัน) แต่**ยังเปิดดูเนื้อหาไม่ได้** ถ้าเปิดไม่ได้ ให้ส่งชื่อ plugin/เครื่องมือในแต่ละโพสต์ หรือแคปหน้าจอแคปชันมาแทน | เครือข่ายของ session นี้ไม่อนุญาต instagram.com และหน้า IG มักต้องล็อกอินก่อนถึงจะเห็นแคปชัน |
| 2 | คอมเป็น **Windows หรือ Mac** | คำสั่ง ที่อยู่ไฟล์ และวิธีแก้ claude-mem ต่างกัน |
| 3 | **claude-mem มีปัญหาอะไร**: ข้อความ error หรือแคปจอ, ติดตั้งด้วยวิธีไหน (`npx` / `/plugin` / `npm install -g`), ใช้กับอะไร (Claude Code / Claude Desktop / อื่น) | ใช้ระบุสาเหตุให้ตรงจุด |
| 4 | อยากให้หน้า Desktop ออกมา**แบบไหน**: โล่งสุด / มีโฟลเดอร์หลักไม่กี่อัน / มี widget | ใช้กำหนดโครงสร้างใน Phase 4 |

---

## 1. ลำดับงานภาพรวม

| Phase | งาน | ทำที่ไหน | ต้องเชื่อมคอม |
|---|---|---|---|
| 0 | คัดแยกลิงก์ IG และตรวจความปลอดภัย | ใน session นี้ (cloud) | ไม่ |
| 1 | เชื่อมคอม, เช็กสภาพเครื่อง, **สำรองข้อมูล** | บนคอม | ใช่ |
| 2 | แก้ claude-mem | บนคอม | ใช่ |
| 3 | ติดตั้ง plugin ทีละรอบ | บนคอม | ใช่ |
| 4 | จัดหน้า Desktop ใหม่ | บนคอม | ใช่ |
| 5 | ตั้งค่า AI free token (เฉพาะตัวที่ผ่านการตรวจ) | บนคอม | ใช่ |

**เหตุผลของลำดับนี้**
- **สำรองก่อนแตะอะไรทั้งนั้น** ถ้าพลาดจะย้อนกลับได้
- **แก้ claude-mem ให้จบก่อนลง plugin ใหม่** ถ้าลงพร้อมกันแล้วพัง จะไม่รู้ว่าตัวไหนเป็นต้นเหตุ
- **จัด Desktop หลังลง plugin** เพราะ installer, config และคู่มือที่ได้จากการติดตั้งจะได้เข้าโฟลเดอร์ที่ถูกที่ตั้งแต่แรก

---

## Phase 0: คัดแยกลิงก์ IG

แบ่งลิงก์เป็น 4 กลุ่ม:

- **A. Claude Code plugin / skill / MCP**
- **B. ส่วนเสริมหน้า Desktop** (widget, launcher, ธีม, ตัวจัดไฟล์)
- **C. AI free token / เครดิตฟรี**
- **D. อื่น ๆ / ซ้ำ / ไม่น่าเชื่อถือ**

**ตรวจทุกลิงก์ก่อนติดตั้ง**
- แหล่งที่มาจริงต้องเป็น GitHub repo หรือเว็บทางการ ไม่ใช่ลิงก์ย่อ หรือไฟล์ `.exe` จาก Google Drive
- ดูจำนวนดาว, วันที่อัปเดตล่าสุด และ issue ที่ค้างอยู่
- ดูว่าขอสิทธิ์อะไรบ้าง: plugin ที่มี **hooks** รันคำสั่งบนเครื่องได้ทุกครั้งที่ Claude ทำงาน
- ดูว่าซ้ำกับของที่มีอยู่ไหม เช่น memory plugin 2 ตัวจะชนกันกับ claude-mem

ผลการตรวจ: ✅ ลงได้ · ⚠️ ลงได้แต่ต้องระวัง · ❌ ไม่ลง

| # | ลิงก์ / ชื่อ | กลุ่ม | แหล่งจริง | ผลตรวจ | หมายเหตุ |
|---|---|---|---|---|---|
| 1 | https://www.instagram.com/share/GGGKjkDB3 | | | ⏳ รอเปิดดู | |
| 2 | https://www.instagram.com/share/DdmMvYfOr | | | ⏳ รอเปิดดู | |
| 3 | https://www.instagram.com/share/FaHjivyat | | | ⏳ รอเปิดดู | |
| 4 | https://www.instagram.com/share/FiTB5VpXy | | | ⏳ รอเปิดดู | |
| 5 | https://www.instagram.com/share/GbpuSrRZ9 | | | ⏳ รอเปิดดู | |
| 6 | https://www.instagram.com/share/JBMfF9hgd | | | ⏳ รอเปิดดู | |
| 7 | https://www.instagram.com/share/JSY2mdYRH | | | ⏳ รอเปิดดู | |
| 8 | https://www.instagram.com/share/DoQuYnCxW | | | ⏳ รอเปิดดู | |
| 9 | https://www.instagram.com/share/G0mTybRoV | | | ⏳ รอเปิดดู | |
| 10 | https://www.instagram.com/share/IYddRLnX0 | | | ⏳ รอเปิดดู | |
| 11 | https://www.instagram.com/share/FSl0L6xLo | | | ⏳ รอเปิดดู | |
| 12 | https://www.instagram.com/share/GDFCHwflB | | | ⏳ รอเปิดดู | |
| 13 | https://www.instagram.com/share/FSURBK6sG | | | ⏳ รอเปิดดู | |
| 14 | https://www.instagram.com/share/FVsZyuY-W | | | ⏳ รอเปิดดู | |
| 15 | https://www.instagram.com/share/NqMopOKbc | | | ⏳ รอเปิดดู | |
| 16 | https://www.instagram.com/share/BpZZkccteD | | | ⏳ รอเปิดดู | |
| 17 | https://www.instagram.com/share/EwxO2w18e | | | ⏳ รอเปิดดู | |
| 18 | https://www.instagram.com/share/F4LF3kSpI | | | ⏳ รอเปิดดู | |
| 19 | https://www.instagram.com/share/F2O6j3-SF | | | ⏳ รอเปิดดู | |
| 20 | https://www.instagram.com/share/FVfwDFiQY | | | ⏳ รอเปิดดู | |
| 21 | https://www.instagram.com/share/F2tY3X8Vv | | | ⏳ รอเปิดดู | |
| 22 | https://www.instagram.com/share/GM_NkVP_6 | | | ⏳ รอเปิดดู | |
| 23 | https://www.instagram.com/share/F1GdXC0ho | | | ⏳ รอเปิดดู | |
| 24 | https://www.instagram.com/share/F3jM5GITy | | | ⏳ รอเปิดดู | |
| 25 | https://www.instagram.com/share/JOo8-Hm-F | | | ⏳ รอเปิดดู | |
| 26 | https://www.instagram.com/share/ERpQlIRK5 | | | ⏳ รอเปิดดู | |
| 27 | https://www.instagram.com/share/GfKfZkdM1 | | | ⏳ รอเปิดดู | |
| 28 | https://www.instagram.com/share/ENtVLK3T3 | | | ⏳ รอเปิดดู | |
| 29 | https://www.instagram.com/share/HYh3afUk1 | | | ⏳ รอเปิดดู | |
| 30 | https://www.instagram.com/share/GAoer9d20 | | | ⏳ รอเปิดดู | |
| 31 | https://www.instagram.com/share/DlstJ26TV | | | ⏳ รอเปิดดู | |
| 32 | https://www.instagram.com/share/Gu0bTJfV3 | | | ⏳ รอเปิดดู | |
| 33 | https://www.instagram.com/share/IgjqDzGJP | | | ⏳ รอเปิดดู | |
| 34 | https://www.instagram.com/share/GEtsTeQ3u | | | ⏳ รอเปิดดู | |
| 35 | https://www.instagram.com/share/Ilk4Cm2Y2 | | | ⏳ รอเปิดดู | |

---

## Phase 1: เชื่อมคอม + สำรองข้อมูล

**วิธีเชื่อม**: ในแอป Claude Desktop ไปที่ Settings → Claude Code → Remote Control แล้วเลือกโฟลเดอร์ หรือรัน `claude remote-control` ใน terminal ที่โฟลเดอร์ที่จะให้ทำงาน

> **ข้อจำกัดสำคัญ**: session บน cloud เชื่อมได้เฉพาะโฟลเดอร์ทั่วไป เช่น `Desktop` ใช้ทั้ง home folder ไม่ได้ และใช้โฟลเดอร์ซ่อนอย่าง `~/.claude` กับ `~/.claude-mem` ไม่ได้
> **ดังนั้น Phase 2 และ 3 (แก้ claude-mem, ลง plugin) ต้องทำใน session ที่รันบนคอมโดยตรง** คือ Claude Code บนเครื่อง หรือแอป Claude Desktop ส่วน Phase 4 (จัด Desktop) ทำผ่าน Remote Control ได้

**เช็กสภาพเครื่อง** (อ่านอย่างเดียว ไม่แก้อะไร): เวอร์ชัน Node.js, เวอร์ชัน Claude Code, พื้นที่ดิสก์ที่เหลือ

**สำรองข้อมูล** (copy ไปไดรฟ์อื่น หรือ zip เก็บไว้)
- `~/.claude/` : settings และ plugin ของ Claude Code
- `~/.claude-mem/` : ความจำทั้งหมดของ claude-mem (`claude-mem.db`)
- ทั้งโฟลเดอร์ Desktop

---

## Phase 2: แก้ claude-mem

**ข้อมูลจาก README ทางการ** (github.com/thedotmack/claude-mem, เช็กเมื่อ ธ.ค. 2026)
- ต้องใช้ **Node.js 20.19 ขึ้นไป (สาย 20.x) หรือ 22.12 ขึ้นไป** ส่วน Bun จะติดตั้งให้เองถ้ายังไม่มี และต้องใช้ Claude Code รุ่นล่าสุด
- วิธีติดตั้งที่ถูกต้องมี 2 แบบ
  - `npx claude-mem install`
  - หรือใน Claude Code: `/plugin marketplace add thedotmack/claude-mem` แล้วตามด้วย `/plugin install claude-mem`
- ⚠️ **`npm install -g claude-mem` ลงแค่ library** ไม่ลง hooks และ worker ให้ อาการที่เห็นคือ "ลงแล้วแต่ไม่จำอะไรเลย"
- **บน Windows** ตัวเรียกใช้งานอยู่ที่ `%LOCALAPPDATA%\claude-mem\bin\claude-mem.exe` ต้องปิดแล้วเปิด terminal หรือแอปใหม่หลังติดตั้ง
- ไฟล์ตั้งค่าอยู่ที่ `~/.claude-mem/settings.json` (กำหนดโมเดล, พอร์ต worker, log level) ส่วนฐานข้อมูลอยู่ที่ `~/.claude-mem/claude-mem.db`

**ขั้นตอนวินิจฉัย**
1. `node -v` : เช็กว่าเวอร์ชันถึงเกณฑ์
2. `npx claude-mem doctor` : เครื่องมือตรวจของ claude-mem เอง (ตรวจ Bun, hook launcher, worker) เก็บผลไว้ทั้งหมด
3. `npx claude-mem status` : เช็กว่า worker รันอยู่ไหม และใช้พอร์ตอะไร
4. เปิด `http://localhost:<พอร์ต>/` ในเบราว์เซอร์ ดูว่ามีข้อมูลบันทึกเข้ามาหรือไม่
5. ไล่แก้ตามอาการ:

| อาการ | สาเหตุที่น่าจะเป็น | ทางแก้ |
|---|---|---|
| ลงแล้วไม่มีอะไรเกิดขึ้นเลย | ลงด้วย `npm install -g` | ลงใหม่ด้วย `npx claude-mem install` |
| hooks ฟ้อง `Executable not found in $PATH: "claude-mem"` | PATH ยังไม่อัปเดต | ปิดแล้วเปิด terminal/แอปใหม่ แล้วรัน `doctor` |
| `npm : The term 'npm' is not recognized` | ยังไม่มี Node.js หรือ Node ไม่อยู่ใน PATH | ลง Node.js LTS จาก nodejs.org แล้วเปิด terminal ใหม่ |
| worker ไม่ขึ้น | พอร์ตชนกับโปรแกรมอื่น หรือ Bun มีปัญหา | ดูผล `doctor` / เปลี่ยนพอร์ตใน `settings.json` |
| กินโควตา Claude เร็ว | ตัวสรุปความจำใช้ Claude ทำงาน | พิจารณาเปลี่ยน provider (ดู Phase 5) |

6. ถ้ายังไม่หาย: ดู `npx claude-mem --help` ว่ามีคำสั่ง `repair` ไหม → ถ้าไม่ได้ผล ถอนแล้วลงใหม่ (**สำรอง `claude-mem.db` ก่อน**) → ถ้ายังไม่หายอีก ทำ bug report ด้วย `npm run bug-report` ในโฟลเดอร์ `~/.claude/plugins/marketplaces/thedotmack`

---

## Phase 3: ติดตั้ง plugin ทั้งหมด

**กติกา**: ลงครบทุกตัวตามที่ต้องการได้ แต่**ไม่ลงรวดเดียว** แบ่งเป็นรอบละ 3–5 ตัว ทดสอบให้ผ่านก่อนแล้วค่อยลงรอบถัดไป

1. สำรอง `~/.claude/` ก่อนเริ่มแต่ละรอบ
2. ติดตั้ง: `/plugin marketplace add <owner>/<repo>` แล้วตามด้วย `/plugin install <ชื่อ>`
3. ทดสอบหลังลงทุกรอบ: เปิด session ใหม่ แล้วดูว่า
   - เริ่มทำงานช้าลงไหม
   - context เต็มเร็วขึ้นไหม (ดูด้วย `/context`)
   - มี error จาก hooks ไหม
4. ถ้ามีปัญหา ให้ปิดตัวที่เพิ่งลงผ่านเมนู `/plugin` แล้วไล่หาทีละตัว

**ทำไมไม่ควรเปิดใช้ทุกตัวพร้อมกันตลอดเวลา**: คำอธิบาย skill และ MCP ของทุก plugin ถูกโหลดเข้า context ทุก session ผลคือ token หมดเร็ว Claude เลือกเครื่องมือผิด และ hooks อาจชนกัน **แนะนำให้ลงไว้ครบ แต่เปิดเฉพาะตัวที่ใช้จริง**

| ชื่อ plugin | แหล่ง | รอบที่ | สถานะ | หมายเหตุ |
|---|---|---|---|---|
| *(รอลิงก์จาก Phase 0)* | | | | |

---

## Phase 4: จัดหน้า Desktop ใหม่ทั้งหมด

1. **สำรวจ** (อ่านอย่างเดียว): ทำรายการไฟล์ทั้งหมดบน Desktop พร้อมขนาด ประเภท และวันที่แก้ไขล่าสุด แล้วสรุปเป็นตาราง
2. **เสนอโครงสร้าง** ให้คุณดูและอนุมัติก่อน
3. **สำรอง** ทั้ง Desktop
4. **ย้ายไฟล์ตามแผน** และบันทึกทุกการย้ายลง `move-log.csv` (ย้ายจากไหนไปไหน) ย้อนกลับได้ทุกไฟล์
5. **ไม่ลบไฟล์ใด ๆ** ของที่น่าจะไม่ใช้แล้วจะย้ายไป `90_Archive` ให้คุณตัดสินใจเอง
6. ติดตั้งส่วนเสริมหน้าจอ (กลุ่ม B จากลิงก์ IG) หลังโครงสร้างโฟลเดอร์ลงตัวแล้ว
7. **กติกาดูแลต่อ**: ไฟล์ใหม่ทุกไฟล์ลง `00_Inbox` และเคลียร์ทุกสัปดาห์

**โครงสร้างตั้งต้น** (ปรับได้ตามที่คุณต้องการ):

```
Desktop/
├── 00_Inbox/       ของใหม่ / ดาวน์โหลดชั่วคราว
├── 10_Projects/    งานที่กำลังทำ (แยกโฟลเดอร์ตามโปรเจกต์)
├── 20_Documents/   เอกสาร
├── 30_AI-Tools/    installer, config, คู่มือ, ลิงก์ plugin
├── 40_Media/       รูป วิดีโอ
├── 90_Archive/     ของเก่าที่ยังไม่อยากลบ
└── shortcut แอปที่ใช้ทุกวัน (ไม่เกินราว 6 อัน)
```

---

## Phase 5: AI free token

**แยกประเภทก่อนใช้**

| ประเภท | ตัวอย่าง | ความเสี่ยง |
|---|---|---|
| free tier หรือเครดิตฟรีจากผู้ให้บริการทางการ | Google AI Studio, โมเดลฟรีบน OpenRouter, Groq | **ต่ำ** สมัครเองและ key เป็นของเรา (ควรเช็กเงื่อนไขล่าสุดอีกครั้ง) |
| API key ที่แจกในโพสต์ หรือ proxy "ใช้ Claude/GPT ฟรีไม่จำกัด" | ลิงก์แจก key, เว็บตัวกลาง | **สูง** key อาจเป็นของที่ขโมยมา ข้อความและไฟล์ทุกอย่างที่ส่งผ่าน proxy คนอื่นอ่านได้ และอาจผิดเงื่อนไขจนบัญชีโดนแบน |
| เหรียญคริปโตที่เรียกว่า "token" | เหรียญที่ผูกกับโปรเจกต์ AI | **ไม่ใช่เครดิต AI** ใช้เรียก AI ไม่ได้ |

**กติกา**
- ห้ามใส่ API key ลงไฟล์ใน repo และห้ามแปะ key ในแชต
- ห้ามต่อ proxy ที่ไม่รู้จักเข้ากับ Claude Code
- **ไอเดียประหยัดโควตา**: claude-mem มีตัวเชื่อม OpenRouter อยู่ในโค้ด ถ้าได้ key ฟรีที่ถูกต้อง อาจตั้งให้ claude-mem ใช้โมเดลฟรีเป็นตัวสรุปความจำแทน Claude ได้ (ต้องเช็กในคู่มือ config ของ claude-mem ก่อน)

---

## Checklist สถานะ

- [x] ร่างแผน
- [x] ได้ลิงก์ IG (35 ลิงก์)
- [ ] เปิดดูเนื้อหาแต่ละลิงก์ได้
- [ ] รู้ระบบปฏิบัติการ (Windows / Mac)
- [ ] ได้ error ของ claude-mem
- [ ] Phase 0: คัดแยกลิงก์เสร็จ
- [ ] Phase 1: เชื่อมคอมและสำรองข้อมูลเสร็จ
- [ ] Phase 2: claude-mem ใช้งานได้
- [ ] Phase 3: ลง plugin ครบทุกรอบ
- [ ] Phase 4: จัด Desktop เสร็จ
- [ ] Phase 5: ตั้งค่า AI token เสร็จ
