# แผนงาน: จัดระบบ AI tools + หน้า Desktop ใหม่

อัปเดต: 20 ธ.ค. 2026 · สถานะ: **ลงมือทำบนคอม** (Phase 1–3 เสร็จ, แมวทำถึง Task 4)

**งานที่เหลือทั้งหมดรวมไว้ใน [PROMPT-RUN-ALL.md](PROMPT-RUN-ALL.md)** เปิดโหมด Auto ในแชทบนคอม แล้วสั่งบรรทัดเดียวให้ทำรวดจนจบ:
แมว → โมเดลแมว (1ข) → ของเล่นและของตกแต่งแมว (1ค) → Dock → แจ้งเตือน → หิมะ/ชุดธีม/ศูนย์ควบคุม/หน้ารวมแอป → เก็บตก (หน้าเปิดใช้ครั้งแรก, สถานะว่าง, ทดสอบรวม)

**โมเดลแมวที่แก้และแชร์ได้** ([PROMPT-CAT-MODELS.md](PROMPT-CAT-MODELS.md), รูปแบบไฟล์ [cat-pet/MODEL-PACK.md](cat-pet/MODEL-PACK.md))
- ทำแล้ว: เครื่องยนต์อ่าน, วาด, ส่งออก และนำเข้าภาพจาก AI
- ภาพต้นแบบท่าทางอยู่ที่ [design/cat/guides](design/cat/guides) และแพ็กตัวอย่างอยู่ที่ [design/cat/packs](design/cat/packs)
- รอ: แชทบนคอมทำหน้าโมเดลแมว (ขั้น 1ข) ภาพแมวจาก AI ครบ 18 ท่าแล้ว และเปลี่ยนสีได้แล้ว (แมวรุ่นแรกซ่อนไว้)

**ของเล่นและของตกแต่งแมว** ([PROMPT-CAT-PLAY.md](PROMPT-CAT-PLAY.md), ภาพตัวอย่าง [design/cat/play-preview.gif](design/cat/play-preview.gif))
- ทำแล้ว: ลูกบอล หนูของเล่น ไหมพรม หยิบขว้างด้วยเมาส์ ไม้ตกแมวห้อยจากเมาส์ คอนโดแมว เบาะ กล่อง ที่ลับเล็บ หญ้าแมว
- รอ: แชทบนคอมทำเมนูของเล่นและหน้าของตกแต่ง (ขั้น 1ค)

**ยังไม่อยู่ในคิว (รอคุณตัดสินใจ)**
- ปรับหน้าตาส่วนที่มีอยู่แล้ว (island, Orbit, วิดเจ็ต, หน้าตั้งค่า, เมนู tray, โหมดแก้ไขวิดเจ็ต) ให้เข้ากับดีไซน์ใหม่
- ไอคอนแอป (G4-5 ยังไม่ได้เลือก)
- push โค้ดและออกเวอร์ชันใหม่ของ Aura Desk (แชทบนคอม commit ในเครื่องเท่านั้น)
- กระจกน้ำ (PROMPT-SEASON-THEME ขั้น 8) ทำเมื่อพิมพ์ "ทำขั้น 8"
- แมวแบบภาพวาดละเอียด (แพ็กช่อง 384×320) และแมว 3D (จองชนิด model3d ไว้แล้ว ต้องมีโมเดลจาก Blender และไลบรารี glTF)
- จัด Desktop (Phase 4) ยังพักไว้

**ตอนเปิดคอมครั้งแรก ใช้ prompt ใน [PROMPTS.md](PROMPTS.md)** (ใช้ไปแล้ว)

---

## 0. ข้อมูลที่ยังต้องการก่อนเริ่ม

| # | ต้องการ | ทำไม |
|---|---|---|
| 1 | ✅ อ่านลิงก์ IG ครบ 35 โพสต์และจัดกลุ่มแล้ว → ดู [IG-LINKS.md](IG-LINKS.md) **ที่เหลือคือ** โพสต์ [#9](https://www.instagram.com/ultra.skills/reel/DfII6u2Nl_p/), [#19](https://www.instagram.com/madetoscale2026/reel/Dg4iI52xeU-/), [#33](https://www.instagram.com/maxjohnscn/reel/Dg-hSEWIoKs/), [#34](https://www.instagram.com/maxjohnscn/reel/Dg-00OqNBY8/) ที่ไม่บอกชื่อเครื่องมือ ส่ง DM ที่ได้รับหรือแคปหน้าจอวิดีโอมาได้เลย | แคปชันของโพสต์พวกนี้ให้ "คอมเมนต์เพื่อขอลิงก์" ไม่มีชื่อเครื่องมือ |
| 2 | ✅ **Windows 11 Pro, RAM 32 GB DDR5, การ์ดจอ RTX 3050 (VRAM 6 GB)** รายละเอียดใน Phase 1 | ใช้เลือกคำสั่งและวิธีแก้ claude-mem และยืนยันว่ารันโมเดลฟรีในเครื่องได้ |
| 3 | ✅ **claude-mem มีปัญหาอะไร**: พบสาเหตุแล้ว เครื่องไม่มี Bun ดู Phase 2 | ใช้ระบุสาเหตุให้ตรงจุด |
| 4 | ⏸️ **ตัวอย่าง Desktop เวอร์ชันเก่า** (งาน Desktop พักไว้ ยังไม่ต้องส่ง) ไฟล์ใหญ่เกิน 30 MB ไม่ต้องส่งทั้งก้อน วิธีส่งดูใน Phase 4 | ใช้เป็นต้นแบบโครงสร้างใน Phase 4 |
| 5 | ✅ **แมวเดินเล่น**: ปรับแต่งได้ทั้งหมด, มีทั้งพิกเซลและอนิเมะ (3D ทีหลัง), ทำได้ทุกอย่างเหมือนแมวจริง → ต้นแบบเสร็จแล้ว ดู [cat-pet/README.md](cat-pet/README.md) | ใช้ออกแบบ Phase 6 |

---

## 1. ลำดับงานภาพรวม

| Phase | งาน | ทำที่ไหน | ต้องเชื่อมคอม |
|---|---|---|---|
| 0 | คัดแยกลิงก์ IG และตรวจความปลอดภัย | ใน session นี้ (cloud) | ไม่ |
| 1 | เชื่อมคอม, เช็กสภาพเครื่อง, **สำรองข้อมูล** | บนคอม | ใช่ |
| 2 | แก้ claude-mem | บนคอม | ใช่ |
| 3 | ติดตั้ง plugin ทีละรอบ | บนคอม | ใช่ |
| 4 | จัดหน้า Desktop ใหม่ **(พักไว้)** | บนคอม | ใช่ |
| 5 | ตั้งค่า AI free token (เฉพาะตัวที่ผ่านการตรวจ) | บนคอม | ใช่ |
| 6 | โปรเจกต์เสริม: แมวเดินเล่นบน Desktop (ทำเองทั้งหมด) | ต้นแบบทำใน cloud ได้ ส่วนตัวแอปจริงทดสอบบนคอม | ตอนท้าย |

**ลำดับที่ตกลงล่าสุด (18 ธ.ค.)**: ทำเรื่อง plugin กับ free token ก่อน คือ Phase 1 → 2 → 3 และ Phase 5 (ทำก่อนหรือหลัง Phase 3 ก็ได้) ส่วน **Phase 4 จัด Desktop พักไว้** และ Phase 6 แอปแมวทำทีหลัง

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

**ผลการคัดแยก** (รายละเอียดเต็มอยู่ใน [IG-LINKS.md](IG-LINKS.md)):

| กลุ่ม | โพสต์ | สรุปสั้น ๆ |
|---|---|---|
| A. Claude plugin / skill / connector | 8 | ลิสต์ 30 plugin (ยืนยัน repo ได้ 24 ตัว อีก 6 ตัวยังหาไม่เจอ) + connector 5 ตัว + อีก 4 โพสต์ที่ไม่บอกชื่อ |
| B. ส่วนเสริมหน้า Desktop | 13 | Pinbar, Oysyl (dock และ widget), Argus (Task Manager), TwinDesk, เบราว์เซอร์ใหม่ 2 ตัว ทั้งหมดใช้กับ Windows |
| C. AI free token | 7 | OmniRoute, NVIDIA API ฟรี, Qwen 4 ในเครื่อง ไม่มีตัวไหนเป็น "Claude ฟรี" จริง |
| D. ชิ้นส่วน UI | 4 | tab bar, sidebar, UI kit แดชบอร์ด ใช้ตอนทำแอป ไม่เกี่ยวกับ Desktop |
| E. ไม่เกี่ยว / เสี่ยง | 3 | บอทเทรด AI (โฆษณา) ❌, โพสต์แมว #22 → ทำเองใน Phase 6 |
---

## Phase 1: เชื่อมคอม + สำรองข้อมูล

**วิธีเชื่อม**: ในแอป Claude Desktop ไปที่ Settings → Claude Code → Remote Control แล้วเลือกโฟลเดอร์ หรือรัน `claude remote-control` ใน terminal ที่โฟลเดอร์ที่จะให้ทำงาน

> **ข้อจำกัดสำคัญ**: session บน cloud เชื่อมได้เฉพาะโฟลเดอร์ทั่วไป เช่น `Desktop` ใช้ทั้ง home folder ไม่ได้ และใช้โฟลเดอร์ซ่อนอย่าง `~/.claude` กับ `~/.claude-mem` ไม่ได้
> **ดังนั้น Phase 2 และ 3 (แก้ claude-mem, ลง plugin) ต้องทำใน session ที่รันบนคอมโดยตรง** คือ Claude Code บนเครื่อง หรือแอป Claude Desktop ส่วน Phase 4 (จัด Desktop) ทำผ่าน Remote Control ได้

**ผลเช็กเครื่องจริง** (18 ธ.ค. 2026 โดยแชท "Instagram reel review" ที่รันบนคอม อ่านอย่างเดียว ไม่ได้แก้อะไร)

| รายการ | ผล |
|---|---|
| Windows | 11 Pro 26H1 (10.0.28000) |
| RAM | 32 GB DDR5 (ใช้ได้ 31.4 GB) |
| การ์ดจอ | NVIDIA RTX 3050, VRAM 6 GB (+ Intel iGPU) |
| Node.js / npm | v24.21.0 / 11.19.0 (ผ่านเกณฑ์ claude-mem) |
| Claude Code / Git | 2.1.316 / 2.56.0 |
| Bun | ❌ **ไม่มี** (ต้นเหตุที่ claude-mem พัง) |
| พื้นที่ว่าง | C: 29 GB จาก 476 (**เหลือน้อย**) · D: 416 GB · E: 76 GB |
| ขนาดที่ต้องสำรอง | `~/.claude` 3.08 GB (24,804 ไฟล์) · `~/.claude-mem` ไม่ถึง 1 MB |

**ทำงานคู่กับแชทบนคอม**: แชท "Instagram reel review" (โฟลเดอร์ `D:\widget`) เป็นตัวลงมือบนเครื่อง ส่วนแชทวางแผนบน cloud เป็นตัววางแผนและตรวจผล สองแชทคุยกันได้แล้ว

**เช็กสภาพเครื่อง** (อ่านอย่างเดียว ไม่แก้อะไร): เวอร์ชัน Node.js, เวอร์ชัน Claude Code, พื้นที่ดิสก์ที่เหลือ, รุ่นการ์ดจอ (มีผลกับความเร็วตอนรันโมเดลในเครื่อง)

**สำรองข้อมูล** ✅ เสร็จแล้ว (18 ธ.ค.) ที่ `D:\Backups\claude-2026-12-18\` ใช้ robocopy แบบ copy อย่างเดียว: `.claude` 24,816 ไฟล์ 3.3 GB, `.claude-mem` 85 ไฟล์ ล้มเหลว 0 ไฟล์ (ในนั้นมีไฟล์ล็อกอิน Claude ห้ามอัปโหลดไปไหน)
- `~/.claude/` : settings และ plugin ของ Claude Code
- `~/.claude-mem/` : ความจำทั้งหมดของ claude-mem (`claude-mem.db`)
- ทั้งโฟลเดอร์ Desktop

---

## Phase 2: แก้ claude-mem

**ผลวินิจฉัยจริง (18 ธ.ค.)**: ติดตั้งถูกวิธีแล้ว (plugin `claude-mem@thedotmack` v17.2.4 จาก marketplace, ไม่มีตัว npm global) แต่ **เครื่องไม่มี Bun** worker จึงเปิดไม่ขึ้นทุกครั้งที่เริ่ม session (log ฟ้อง `Bun runtime not found ... requires Bun because it uses bun:sqlite`) ผลคือ **ยังไม่เคยมี `claude-mem.db` เลย** ความจำไม่เคยถูกบันทึก จึงไม่มีอะไรหาย
→ **ทางแก้**: ลง Bun จากแหล่งทางการ (ตัวติดตั้งจาก bun.sh หรือ `winget install Oven-sh.Bun`) → เปิด terminal ใหม่ → เปิด Claude Code ใหม่ → เช็กว่า worker ขึ้นและมีไฟล์ `claude-mem.db` เกิดขึ้น (รอคุณตกลงก่อนลง)
⚠️ `~/.claude-mem/settings.json` อาจมี API key อยู่ ห้ามเปิดโชว์ในแชท

**ผลการแก้ (18 ธ.ค. 22:34)**: ✅ ลง Bun 1.4.5 ผ่าน winget (เช็ก hash แล้ว) → ตัวเรียก `claude-mem.exe` ติดตั้งแล้ว → worker รันได้ที่พอร์ต 37742 (เปิด http://localhost:37742/ ได้) → **`claude-mem.db` เกิดขึ้นครั้งแรก**
- ใช้ winget เท่านั้น (สคริปต์ install.ps1 ของ bun.sh ถูกโหมด Auto บล็อก)
- claude-mem 17.2.4 ไม่มีคำสั่ง `doctor` แล้ว ใช้ `status` แทน
- ✅ หลังรีสตาร์ทแอป: worker รัน, ไม่มี error ใหม่, db มีข้อมูลจาก session แรกแล้ว (observation 6, tool_use 9)

**กล่อง "A hook gave no usable answer"**: มาจาก hook บันทึกกิจกรรมของคุณเอง (`~/.claude/hooks/ai-activity-log.js` ใน settings.json) ซึ่งไม่ส่งคำตอบกลับ **ไม่ใช่ตัวตรวจความปลอดภัย** (security-guidance ไม่มี hook ประเภทนี้) จึงไม่อันตราย ถ้ารำคาญค่อยย้าย hook นี้ไปเป็น PostToolUse ทีหลัง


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

**ของที่มีอยู่แล้วบนเครื่อง (18 ธ.ค.)**: plugin **25 ตัว เปิดอยู่ทั้งหมด**
- superpowers, agent-skills, ui-ux-pro-max, playwright, figma, frontend-design, security-guidance, pyright-lsp, claude-mem, claude-seo, desk-buddy (mod ของคุณเอง), 21st
- อีก 13 ตัวจาก claude-code-workflows (เช่น avoid-ai-writing, seo-content-creation, content-marketing, before-you-build)
- MCP: context7, taskmaster-ai
- skill ใน `~/.claude/skills` ราว 53 ตัว ส่วนใหญ่น่าจะเป็นชุด marketingskills

→ **context หนักอยู่แล้ว** ก่อนลงเพิ่มควรเริ่มที่ **รอบ 0: ตรวจ context** ดูด้วย `/context` ว่าตัวไหนกิน token มาก แล้วปิดตัวที่ไม่ได้ใช้ (ปิดได้ ไม่ต้องถอน)

**ผลรอบ 0 (18 ธ.ค.)**: วัดจากความยาวคำอธิบาย skill/agent/command ÷ 4 (ค่าสูงสุด) และนับการใช้งานจริงจาก `~/.claude.json` กับ log กิจกรรม 7–18 ธ.ค.
- skill มาจาก 3 แหล่ง: plugin ของ Claude Code ราว 23k token · plugin ที่เพิ่มในแอป Claude Desktop ราว 28k token (+ connector ที่ต้องล็อกอินราว 40 ตัว) · `~/.claude/skills` ชุด marketing 70 ตัว ราว 7.9k token
- **ปัญหาหลัก**: รายการยาวจนคำอธิบาย skill ถูกตัดเหลือแค่ "When the…" skill จำนวนมากจึงแทบไม่ถูกเรียกใช้

| กลุ่ม | รายการ | ข้อเสนอ |
|---|---|---|
| plugin Claude Code ที่ไม่เคยใช้ | claude-code-workflows ที่ไม่ได้อยู่ใน CLAUDE.md (javascript-typescript, frontend-mobile-development, backend-development, developer-essentials, git-pr-workflows, content-marketing), agent-skills (ซ้ำกับ superpowers), 21st | ปิด |
| figma ซ้ำ 3 ที่ | plugin Claude Code (ใช้อยู่), plugin ในแอป Desktop (ไม่เคยใช้), connector | ปิดตัวในแอป Desktop |
| plugin ในแอป Desktop ที่ไม่เคยใช้ | small-business (~9.2k), brightdata (~4k), zizi-skills (~3.4k), amd-skills, data, engineering, design, unity, cowork-plugin-management, desktop-commander | ปิด (คุณปิดเองในแอป) · ⚠️ plugin กลุ่มนี้ผูกกับบัญชี ปิดแล้วมีผลกับทุกแชท รวมแชทบนมือถือด้วย ซึ่งช่วยประหยัด token ทุกที่ |
| MCP | taskmaster-ai (ไม่เคยถูกเรียก) | ปิด |
| ให้คุณตัดสิน | claude-seo (~4.4k, hook ทำงานทุกครั้งที่อ่านหรือเขียนไฟล์ แต่ไม่เคยใช้ skill SEO, มีชื่อใน CLAUDE.md), 10x-Team (ใช้ 2 ครั้ง), skill marketing 70 ตัว (ไม่มีสวิตช์ปิด ต้องย้ายโฟลเดอร์ → ไว้รอบหลัง) | |
| เก็บไว้ (ใช้จริง) | claude-mem, superpowers, security-guidance, claude-security, pyright-lsp, context7, anthropic-skills | |
| เก็บไว้ (มีชื่อใน CLAUDE.md) | playwright, frontend-design, ui-design, ui-ux-pro-max, python-development, seo-content-creation, avoid-ai-writing, before-you-build, startup-business-analyst, business-analytics | |

**วิธีปิด**: plugin Claude Code → แชทบนคอมตั้ง `enabledPlugins` เป็น false ให้เฉพาะตัวที่คุณเลือก · plugin ในแอป Desktop → คุณกดปิดเองในแอป · ไม่มีการถอนการติดตั้ง

**ข้อสังเกตจาก claude-mem**: ตัวสรุปความจำของ claude-mem ใช้บัญชี Claude ของคุณ จึงกินโควตา Claude ด้วย → เป็นเหตุผลที่ควรดูขั้น 4c (ให้ claude-mem ใช้โมเดลฟรีแทน)

**การตัดสินใจของคุณ (18 ธ.ค.)**: **ยังไม่ปิดอะไร** (ค่อยปิดทีหลัง) และ**ลงทุกตัวที่เหลือรวดเดียว รวมขั้นที่ 4 แล้วทดสอบครั้งเดียวตอนจบ** ลง workflow framework ทุกตัวด้วย (ไม่ข้ามตามที่ผมเคยแนะนำ)
- สำรอง `~/.claude` ใหม่ 1 ครั้งก่อนเริ่ม แทนการสำรองทุกรอบ
- ยังหยุดถามคุณก่อนเฉพาะกรณี: Headroom (ข้อมูลวิ่งผ่านมัน), ตัวที่ต้องมีบัญชี/จ่ายเงิน/API key, ตัวที่ขอสิทธิ์ admin, ของใหญ่ที่จะลงไดรฟ์ C:
- ทดสอบตอนจบ: session ใหม่ 1 ครั้ง → `/context`, เวลาเริ่ม, error จาก hook, plugin ใหม่ขึ้นครบไหม, claude-mem ยังบันทึกไหม, โมเดลใน Ollama ตอบได้ไหม

**ผลการลงรวดเดียว (18 ธ.ค.)** ✅ สำรองก่อนลงที่ `D:\Backups\claude-2026-12-18-before-plugins` (ตรวจแล้วตรงกัน) · ลงด้วย `claude plugin` CLI ระดับผู้ใช้ **21 plugin จาก 15 marketplace** · settings.json เปลี่ยนแค่ `enabledPlugins` กับ `extraKnownMarketplaces` ไม่มี hook เพิ่มใน settings.json · **ยังไม่ได้ปิดอะไร**

| รอบ | ลงแล้ว |
|---|---|
| 1 | anthropics/skills (document, example, claude-api, academy-guide, discernment-nudge), andrej-karpathy-skills (ย้ายไป multica-ai, ไม่ได้ลง CLAUDE.md ของมัน), humanizer |
| 2 | caveman |
| 3 | bmad-core-tools + bmad-method, gstack (skill 10 ตัว, 1.2 GB บน C:, ไม่ลง Chromium), ecc, mattpocock-skills |
| 4 | graphify, understand-anything, last30days, career-ops |
| 5 | taste-skill, impeccable, ppt-master (ไม่ได้ลงไลบรารี Python ของมัน เพราะต้องใช้ Python 3.10–3.14 แต่เครื่องมี 3.15.2) |
| 6 | hyperframes · marketingskills มีอยู่แล้วครบ 53 ตัว |

**ไม่ลง (คุณตัดสินแล้ว 18 ธ.ค.: ข้ามถาวร)**
- **Headroom** ❌ แนะนำไม่ลง: `headroom wrap claude` ตั้ง `ANTHROPIC_BASE_URL` ให้ไปผ่าน proxy ของมัน ทั้งข้อมูลและ token ล็อกอิน Claude จะวิ่งผ่านมัน ขัดกติกาของแผน
- **Agent-Reach** ❌ แนะนำไม่ลง: ไม่ใช่ plugin ของ Claude และตอนใช้แต่ละเว็บครั้งแรกจะคัดลอกข้อมูลล็อกอินของเว็บนั้นจาก Chrome

**ผลทดสอบครั้งเดียวตอนจบ** (session ใหม่)
- token ที่โหลดตลอดเวลา ~90k · **ECC ตัวเดียว ~50k** · plugin ใหม่ตัวอื่นรวม ~14k
- `/context` ตอนเริ่ม 54.4k จาก 1M · skill ทั้งหมด 913 ตัว คำอธิบายถูกตัดเหลือไม่ถึง 20 token ต่อตัว (ถูกตัดหนักกว่าเดิม)
- เริ่มจนได้คำตอบแรก ~11 วินาที · ครั้งแรกเท่านั้น: career-ops รัน npm install (~22 วินาที), impeccable โหลด engine 28 MB
- graphify เพิ่มเวลาได้ถึง ~0.6 วินาทีต่อการเรียกเครื่องมือ 1 ครั้ง
- ECC GateGuard บล็อกคำสั่ง Bash แรกจนกว่าโมเดลจะยืนยันข้อมูลก่อน
- Caveman ทำให้คำตอบสั้นห้วนทุก session
- claude-mem ยังบันทึกปกติ (ข้อความ "plugin dependencies are missing" ตอนเริ่มไม่มีผล)
- ไดรฟ์ C: เหลือ 28 GB

**รอบปิด (ทำเมื่อคุณพร้อม)**: แนะนำปิด **ECC ก่อน** (50k token, 30 hook, มีตัวบล็อก, จัดรูปโค้ดอัตโนมัติตอนจบ) → Caveman (ถ้าไม่ชอบคำตอบห้วน) → ตัวซ้ำ (humanizer กับ avoid-ai-writing, สำเนาซ้ำใน example-skills, webapp-testing กับ playwright) → รายการจากรอบ 0

**ผลรอบปิด (18 ธ.ค. 23:16)** ✅ สำรอง settings ก่อนที่ `D:\Backups\settings-before-disable-20261218-231606` · **ปิด (ไม่ถอน) 12 ตัว**: ecc, caveman, humanizer, example-skills, javascript-typescript, frontend-mobile-development, backend-development, developer-essentials, git-pr-workflows, content-marketing, agent-skills, 21st

| วัดใน session ใหม่ | ก่อนปิด | หลังปิด |
|---|---|---|
| `/context` ตอนเริ่ม | 54.4k | **44.3k** |
| skill / agent | 913 / 169 | **481 / 73** |
| token ที่โหลดตลอดเวลา | ~90k | **~27.7k** |
| เวลาเริ่ม | ~11 วินาที | **~6 วินาที** |

SessionStart hook ทั้ง 10 ตัวผ่านหมด, Caveman ไม่ถูกใส่เข้ามาแล้ว

**ยังเหลือให้คุณทำเอง**
- plugin ที่ผูกกับบัญชี claude.ai ปิดจาก CLI ไม่ได้ ต้องกดปิดเองในแอป Claude หรือที่ claude.ai: small-business, brightdata, zizi-skills, amd-skills, data, engineering, design, unity, cowork-plugin-management, desktop-commander
- ตัดสินใจเรื่อง claude-seo กับ 10x-Team
- taskmaster-ai เปิดไว้ (ปิดได้แค่รายโปรเจกต์ และเครื่องมือของมันไม่ได้โหลดจนกว่าจะเรียกใช้อยู่แล้ว)

**แผนแบ่งรอบ** (ปรับตามของที่มีอยู่แล้ว)

| รอบ | Plugin | เหตุผล | สถานะ |
|---|---|---|---|
| 0 ตรวจ context | ดู `/context` แล้วปิด plugin ที่ไม่ได้ใช้ | มี 25 ตัวเปิดพร้อมกันอยู่แล้ว | ⏳ |
| 1 พื้นฐาน | Skills by Anthropic, Karpathy Skills, Humanizer | ความเสี่ยงต่ำ · Humanizer ซ้ำกับ avoid-ai-writing ที่มีอยู่ เลือกเปิดตัวเดียว | ⏳ |
| 2 ประหยัด token | Caveman, Headroom | ช่วยประหยัดโควตา ⚠️ Headroom ให้ข้อมูลวิ่งผ่านตัวมันก่อน | ⏳ |
| 3 workflow | ✅ มี Superpowers กับ Agent Skills แล้ว · ที่เหลือ (GSD / BMAD / gstack / ECC / Matt Pocock) **แนะนำให้ข้าม** หรือลองทีละตัวโดยปิด Superpowers ก่อน | ทับซ้อนกัน และ context หนักอยู่แล้ว | ⏳ |
| 4 ค้นคว้า | Graphify, Understand Anything, Last 30 Days, Agent Reach, Career Ops | | ⏳ |
| 5 ดีไซน์ | Taste, Impeccable, PPT Master (✅ UI UX Pro Max มีแล้ว) | Taste กับ Impeccable ซ้อนกับ frontend-design ที่มีอยู่บางส่วน | ⏳ |
| 6 เขียน/วิดีโอ | HyperFrames (Marketing Skills น่าจะมีแล้วใน `~/.claude/skills` ให้เช็กก่อน) | | ⏳ |
| 7 connector | ✅ Playwright มีแล้ว ส่วน Perplexity, Firecrawl, PostHog, Composio ค่อยเพิ่มเมื่อมีบัญชีหรือ API key | ส่วนใหญ่ต้องสมัครบัญชีและบางตัวเสียเงิน | ⏳ |
| รอข้อมูล | Ponytail, REA, Archify, Diagram Design, OpenMontage, I Have ADHD + สิ่งที่อยู่ในโพสต์ #9, 19, 33, 34 | ยังไม่รู้ repo ต้นทาง | ❓ |

---

## Phase 4: จัดหน้า Desktop ใหม่ทั้งหมด (⏸️ พักไว้)

> ตัวเลือกที่เตรียมไว้แล้ว (19 ธ.ค.): **Dock แบบ Mac ใน Aura Desk** แทนการลง Pinbar/Oysyl เป็นตัวเลือกที่ปิดไว้ก่อน prompt และดีไซน์อยู่ที่ [PROMPT-DOCK-MAC.md](PROMPT-DOCK-MAC.md) ทำหลังงานแมวเสร็จ
> ตัวเลือกเพิ่ม (19 ธ.ค.): ศูนย์แจ้งเตือนแทนป๊อปอัปของ Windows + Facebook/IG/LINE/Discord ที่ [PROMPT-NOTIFY-SOCIAL.md](PROMPT-NOTIFY-SOCIAL.md) ทำหลังงาน Dock และ prompt ให้ ChatGPT ออกแบบหน้าตาทั้งหมดที่ [PROMPT-DESIGN-GPT.md](PROMPT-DESIGN-GPT.md)
> ตัวเลือกเพิ่ม (20 ธ.ค.): หิมะบนเดสก์ท็อป ชุดธีมสลับคลิกเดียว ศูนย์ควบคุม หน้ารวมแอป ที่ [PROMPT-SEASON-THEME.md](PROMPT-SEASON-THEME.md) ทำหลังงานแจ้งเตือน

1. **สำรวจ** (อ่านอย่างเดียว): ทำรายการไฟล์ทั้งหมดบน Desktop พร้อมขนาด ประเภท และวันที่แก้ไขล่าสุด แล้วสรุปเป็นตาราง
2. **เสนอโครงสร้าง** ให้คุณดูและอนุมัติก่อน
3. **สำรอง** ทั้ง Desktop
4. **ย้ายไฟล์ตามแผน** และบันทึกทุกการย้ายลง `move-log.csv` (ย้ายจากไหนไปไหน) ย้อนกลับได้ทุกไฟล์
5. **ไม่ลบไฟล์ใด ๆ** ของที่น่าจะไม่ใช้แล้วจะย้ายไป `90_Archive` ให้คุณตัดสินใจเอง
6. ติดตั้งส่วนเสริมหน้าจอ (กลุ่ม B จากลิงก์ IG) หลังโครงสร้างโฟลเดอร์ลงตัวแล้ว
7. **กติกาดูแลต่อ**: ไฟล์ใหม่ทุกไฟล์ลง `00_Inbox` และเคลียร์ทุกสัปดาห์

**ใช้ Desktop เวอร์ชันเก่าเป็นต้นแบบ** (ไฟล์ใหญ่ ส่งผ่านแชตหรือ GitHub ไม่ได้ เพราะจำกัด 25–30 MB) เลือกวิธีใดวิธีหนึ่ง:

| วิธี | ขนาด | ทำเมื่อไร |
|---|---|---|
| **1. แคปหน้าจอ** Desktop เก่า หรือแคปหน้าต่าง File Explorer ที่เปิดโฟลเดอร์หลัก ๆ ไว้ | ภาพละไม่กี่ MB | ส่งในแชตได้เลย |
| **2. ส่งแค่ "ผังโฟลเดอร์"** ไม่ต้องส่งตัวไฟล์ เปิด PowerShell แล้วพิมพ์ `Get-ChildItem "ที่อยู่โฟลเดอร์เก่า" -Recurse -Name | Out-File "$env:USERPROFILE\Desktop\old-tree.txt" -Encoding utf8` จะได้ไฟล์ข้อความเล็ก ๆ ที่แสดงรายชื่อไฟล์และโฟลเดอร์ทั้งหมด (ชื่อภาษาไทยแสดงถูกต้อง) | ไม่กี่ KB | ส่งในแชตได้เลย |
| **3. อัปโหลดขึ้น Google Drive** แล้วบอกชื่อไฟล์ ผมเปิดผ่าน Google Drive connector ได้ (ไฟล์ zip ใหญ่มากอาจเปิดไม่ได้ ใช้รูปหรือเอกสารจะชัวร์กว่า) | ใหญ่ได้ | ตอนไหนก็ได้ |
| **4. รอเชื่อมคอม** ผมอ่านจากเครื่องโดยตรงได้เลย ไม่มีขีดจำกัดขนาด | ไม่จำกัด | ตอนทำ Phase 4 |

→ **แนะนำวิธี 2** ถ้าต้องการแค่ "โครงสร้าง" ไปเป็นต้นแบบ เพราะเล็กที่สุดและครบที่สุด

**โครงสร้างตั้งต้น** (จะปรับตามเวอร์ชันเก่าของคุณ):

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

**จากลิงก์ IG** (กลุ่ม C ใน IG-LINKS.md): เริ่มจาก **NVIDIA API key** (ผู้ให้บริการทางการ) หรือ **Qwen 4 รันในเครื่อง** (✅ **ทำแล้ว 18 ธ.ค.**: Ollama 0.40.21 มีอยู่แล้ว, โมเดลเก็บที่ `E:\Addon Gennerator\AI` ตามที่คุณตั้งไว้, โหลด **qwen3.5:4b** (Q4, 3.3 GB) ตอบภาษาไทยถูก เร็ว 44.5 token/วินาที รันบนการ์ดจอ 100% · เหลือ: คุณสมัคร NVIDIA key เอง · claude-mem ใช้โมเดลฟรีได้ผ่าน OpenRouter (โมเดลฟรี) หรือ Gemini key เท่านั้น ใช้ Ollama ไม่ได้ ⚠️ เครื่องมี VRAM แค่ 6 GB รุ่น 18 GB ที่โพสต์พูดถึงจะล้นไปใช้ RAM และช้ามาก → ใช้รุ่นเล็ก 7B หรือต่ำกว่าแบบ Q4 และเก็บไฟล์โมเดลไว้ไดรฟ์ D:) ก่อน แล้วค่อยพิจารณา **OmniRoute** ⚠️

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

## Phase 6 (โปรเจกต์เสริม): แมวเดินเล่นบน Desktop

**ที่มา**: โพสต์ [#22](https://www.instagram.com/cattylover79/reel/Dg6HZldJqTV/) · **ทำเองทั้งหมด** ทั้งโค้ดและหน้าตาแมว ไม่ลอกเกมในโพสต์

**สเปกเต็ม**: [cat-pet/README.md](cat-pet/README.md) · **ต้นแบบที่ลองเล่นได้**: https://claude.ai/artifact/Kh3EimVmSfov6Aak5AL3By

**สิ่งที่ตกลงกันแล้ว**
- ปรับแต่งได้ทั้งหมด: สายพันธุ์ไทย 8 แบบ, ลาย 7 แบบ, สีขน/ตา/จมูก, รูปร่าง, เครื่องประดับ, นิสัย 5 ด้าน, มีหลายตัว
- สไตล์: **พิกเซล** และ **อนิเมะ** ใช้สมองและโครงกระดูกเดียวกัน ส่วน **3D** เป็นเฟสหลัง
- พฤติกรรมเหมือนแมวจริง: เดิน วิ่ง นั่ง หมอบ นอน เลียขน บิดขี้เกียจ หาว นวดแป้ง ซุ่มตะครุบ กระโดดขึ้นหน้าต่าง กินข้าว ไล่ไหมพรม ไล่เลเซอร์ อ้อนเมื่อถูกลูบ ร้องเมื่อหิว

**ขั้นตอน**
1. ✅ ออกแบบแมวและทำต้นแบบในเบราว์เซอร์ (ทำใน cloud)
2. **เปลี่ยนแผน (19 ธ.ค.)**: ไม่ทำแอปแยกด้วย Tauri แต่ใส่แมวเข้าไปใน **Aura Desk** (แอป .NET 10 WPF ใน `D:\widget`) แบ่งงานกัน 2 แชท
   - ✅ **cloud**: ย้ายต้นแบบทั้งหมดมาเป็นไลบรารี C# ล้วน `cat-pet/engine` (CatPet.Engine) ไม่ขึ้นกับ WPF ผ่านการทดสอบ 63 ข้อ ภาพทุกท่าทั้งพิกเซลและอนิเมะตรงกับต้นแบบ มีคู่มือต่อเข้าโฮสต์ใน [cat-pet/engine/README.md](cat-pet/engine/README.md)
   - **แชทบนคอม (Instagram reel review)**: ทำฝั่ง Aura Desk ได้แก่ หน้าต่างใสหนึ่งบานต่อแมวหนึ่งตัว ขอบหน้าต่าง/วิดเจ็ต/Dock/Island เป็นที่ให้แมวเดิน เมนูใน Orbit, Island และถาด หน้าตั้งค่า เสียง และหยุดเมื่อเล่นเกมเต็มจอ
3. ลองใช้จริงบนคอม แล้วปรับความเร็ว ขนาด และพฤติกรรม **(ต้องเชื่อมคอม)**
4. อนิเมะแบบภาพวาดมือ (ต้องมีภาพวาดแยกชิ้น) → โมเดล 3D (three.js + glTF)

---

## Checklist สถานะ

- [x] ร่างแผน
- [x] ได้ลิงก์ IG (35 ลิงก์)
- [x] อ่านเนื้อหาครบ 35 ลิงก์ + จัดกลุ่ม (IG-LINKS.md)
- [ ] ได้ชื่อเครื่องมือของโพสต์ [#9](https://www.instagram.com/ultra.skills/reel/DfII6u2Nl_p/), [#19](https://www.instagram.com/madetoscale2026/reel/Dg4iI52xeU-/), [#33](https://www.instagram.com/maxjohnscn/reel/Dg-hSEWIoKs/), [#34](https://www.instagram.com/maxjohnscn/reel/Dg-00OqNBY8/)
- [x] สเปกเครื่อง: Windows 11, RAM 32 GB DDR5
- [x] เขียน prompt สำหรับทำบนคอม (PROMPTS.md)
- [ ] ได้ตัวอย่าง Desktop เวอร์ชันเก่า (แคปจอ / ผังโฟลเดอร์ / Google Drive) ⏸️ พักไว้
- [x] ได้ error ของ claude-mem (ไม่มี Bun)
- [x] เช็กเครื่อง (อ่านอย่างเดียว)
- [x] สำรอง `.claude` + `.claude-mem` ไป `D:\Backups\claude-2026-12-18\` (copy ครบ ไม่มีไฟล์ล้มเหลว)
- [x] Phase 0: คัดแยกลิงก์เสร็จ (เหลือ 4 โพสต์ที่ข้อมูลไม่พอ)
- [ ] Phase 1: เชื่อมคอมและสำรองข้อมูลเสร็จ
- [x] Phase 2: claude-mem ใช้งานได้ ✅ (หลังรีสตาร์ท บันทึกเข้า db จริงแล้ว)
- [x] Phase 3: ลง plugin ครบทุกรอบ (21 ตัว · Headroom กับ Agent-Reach ข้ามถาวร)
- [x] Phase 3.1: รอบปิด plugin ฝั่ง Claude Code (12 ตัว, token ตลอดเวลาลดจาก ~90k เหลือ ~27.7k)
- [ ] ปิด plugin ที่ผูกกับบัญชี claude.ai (คุณกดเองในแอป) + ตัดสินใจ claude-seo / 10x-Team
- [ ] Phase 4: จัด Desktop เสร็จ ⏸️ พักไว้
- [ ] Phase 5: ตั้งค่า AI token (Ollama + qwen3.5:4b ✅ · NVIDIA key ⏳ คุณสมัครเอง)
- [x] Phase 6.1: ออกแบบแมว + ต้นแบบในเบราว์เซอร์
- [x] Phase 6.2a: ไลบรารี C# CatPet.Engine (cloud) ทดสอบผ่าน 63 ข้อ
- [ ] Phase 6.2b: ต่อเข้า Aura Desk (แชทบนคอม) → ทดสอบบนคอม → ภาพวาดอนิเมะ → 3D (20 ธ.ค.: Task 1–3 ผ่าน 5/5, 12/12, 18/18 · กำลังทำ Task 4)
- [x] ดีไซน์ครบสำหรับงานในคิว: STYLE-GUIDE ข้อ 1–27, ภาพ GPT 15 ภาพ, Gemini G4-1 ถึง G4-11 (ขาด G4-7, G4-8 ใช้ข้อความแทน), ต้นแบบ G5 และ G5-2
- [x] Phase 6.3a: ระบบโมเดลแมวในเครื่องยนต์ (cloud) ทดสอบผ่านรวม 100 ข้อ + ภาพต้นแบบท่าทาง + แพ็กตัวอย่าง 3 ตัว
- [ ] Phase 6.3b: ให้ AI วาดโมจิพิกเซลใหม่ (คุณ) → แปลงเป็นแพ็ก moji-ai (cloud) → หน้าโมเดลแมว (แชทบนคอม ขั้น 1ข) · 20 ธ.ค.: ภาพครบ 18 ท่า (แผ่น 1 ChatGPT, 2–5 Gemini) เหลือหน้าโมเดลแมวบนคอม · 20 ธ.ค. รอบสอง: เอาแมวรุ่นแรกออก โมจิ AI เปลี่ยนสีแบบ shade ได้ (cloud เสร็จ) ภาพ design/cat/ai/moji-ai-colors.png คลิป moji-ai-reel.mp4 · ท่ากินข้าวช้าลงและปากตรงชาม (ทดสอบผ่าน 129 ข้อ) · 20 ธ.ค. รอบสาม: ตั้งชื่อ Mewander ทำโลโก้และคลิปโปรโมท (design/brand) แมวเริ่มต้นชื่อ ชาเย็น กับ กะทิ เหลือใส่ในแอปบนคอม (ขั้น 1ง ใน PROMPT-RUN-ALL) · 20 ธ.ค. รอบสี่: ภาษาอังกฤษเป็นหลัก เลือกไทยได้ (เครื่องยนต์ Lang, ชื่อแมว Cha Yen/Kati, โลโก้ -th, คลิปโปรโมทและคลิปพรีวิวสองภาษา ทดสอบผ่าน 135 ข้อ) เหลือ Aura Desk ภาษาอังกฤษเป็นค่าเริ่มต้น (ขั้น 1ง)
- [ ] Phase 6.3c: ของเล่นและของตกแต่งแมว · เครื่องยนต์เสร็จ (cloud, ทดสอบผ่านรวม 119 ข้อ ตอนนี้ 129) → เมนูและหน้าของตกแต่ง (แชทบนคอม ขั้น 1ค)
- [ ] งานรวดใน PROMPT-RUN-ALL.md: Dock → แจ้งเตือน → หิมะ/ชุดธีม → เก็บตก
