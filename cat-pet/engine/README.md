# CatPet.Engine — ตัวแมวสำหรับ Aura Desk

ไลบรารี C# (.NET 10) ที่ย้ายมาจากต้นแบบ `cat-pet/index.html` ทั้งชุด ได้แก่ นิสัยแมว 22 สถานะ โครงกระดูก (ขาแบบ IK 2 ท่อน หางแบบโซ่)
ตัววาดภาพในหน่วยความจำ (แบบพิกเซลและแบบอนิเมะ) ฟิสิกส์ (กระโดด ตก ขว้าง) ของเล่น (ชามข้าว ไหมพรม เลเซอร์) เอฟเฟกต์ (Z หัวใจ โน้ต ฝุ่น)
และเสียง (ร้องเหมียว ครางครืด ๆ)

ไลบรารีนี้**ไม่ขึ้นกับ WPF หรือ Win32 เลย** ฝั่ง Aura Desk (โฮสต์) มีหน้าที่บอกตำแหน่งจอ ขอบหน้าต่าง และเมาส์ แล้วนำภาพที่ได้ไปแสดง

```
engine/
├─ CatPet.Engine.slnx
├─ src/CatPet.Engine/        ← ไลบรารี (ให้ Aura Desk อ้างถึงโปรเจกต์นี้)
├─ tests/CatPet.Engine.Tests ← xUnit 63 ข้อ
├─ tools/CatPet.Snapshots    ← วาดภาพรวมทุกท่าออกมาเป็น PNG และสร้างไฟล์เสียง WAV
└─ docs/                     ← ภาพรวมที่วาดไว้แล้ว: poses, breeds, hats-patterns, world
```

```powershell
dotnet test                                                  # ทดสอบทั้งหมด
dotnet run --project tools/CatPet.Snapshots -- snapshots     # ภาพ poses / breeds / hats-patterns / world + เสียง
dotnet run -c Release --project tools/CatPet.Snapshots -- --bench
```

ความเร็ว (วัดบนเครื่อง cloud 4 คอร์ ที่สเกล 125%): แมวพิกเซล 4 ตัวใช้ ~1.2 ms/เฟรม แมวอนิเมะ 4 ตัวใช้ ~4.8 ms/เฟรม รวมทั้งคิดและวาด

---

## หน่วยและพิกัด

- **world** ใช้หน่วยเดียวทั้งโลก แกน y ชี้ลง คำแนะนำ: ใช้ *พิกเซลจริง ÷ สเกลจอหลัก* (DIP ของจอหลัก) ทุกจอ
  แล้วเรียก `cat.Render(primaryScale)` ทุกตัว ภาพที่ได้จะเป็นพิกเซลจริง แมวจึงมีขนาดจริงเท่ากันทุกจอ
- `(cat.X, cat.Y)` คือจุดระหว่างอุ้งเท้า บนพื้นที่แมวยืน
- พิกเซลทุกภาพเป็น **premultiplied 0xAARRGGBB** วางเรียงแถวจากบนลงล่าง ตรงกับ WPF `PixelFormats.Pbgra32`
  และ DIB 32 บิตแบบ top-down ที่ `UpdateLayeredWindow` ใช้

## ลูปหลักของโฮสต์ (โครงตัวอย่าง)

```csharp
var world = new CatWorld();                          // หรือ new CatWorld(seed) เมื่อต้องการให้ผลซ้ำได้
world.SetScreens(screens);                           // ScreenArea(Index, Bounds, WorkArea) ทุกจอ
foreach (var p in LoadProfiles()) world.AddCat(p);   // CatProfile.FromJson(...)

// ทุกเฟรม (CompositionTarget.Rendering หรือ timer ตาม world.SuggestedFps)
world.SetCursor(cursorX, cursorY);                   // GetCursorPos แปลงเป็น world
if (surfacesDirty || everyFewFrames) world.SetSurfaces(CollectSurfaces());
world.Step(dt);                                      // วินาทีจริง ไลบรารีจะซอยเป็นช่วงละไม่เกิน 50 ms เอง
foreach (var cat in world.Cats)
{
    var f = cat.Render(primaryScale);                // CatFrame: Pixels, Width, Height, DeviceLeft, DeviceTop
    foreach (var p in world.Particles)
        if (p.Owner == cat) f.Draw(Sprites.Particle(p, primaryScale), p.X, p.Y);
    catWindows[cat.Id].Update(f);                    // UpdateLayeredWindow ไปที่ (DeviceLeft, DeviceTop)
}
foreach (var e in world.DrainEvents()) HandleSound(e);
```

## หน้าต่างของแมว (แนะนำ)

- ใช้หน้าต่าง Win32 แบบ layered **หนึ่งบานต่อแมวหนึ่งตัว** สไตล์ `WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE`
  แล้วส่งภาพด้วย `UpdateLayeredWindow(..., ULW_ALPHA)`
  - ขนาดภาพ**คงที่** เปลี่ยนเฉพาะเมื่อเปลี่ยนขนาดแมว สไตล์ หรือสเกลจอ จึงแค่ย้ายหน้าต่างไปตาม `DeviceLeft/DeviceTop` ทุกเฟรม
  - พิกเซลที่ alpha = 0 จะปล่อยให้คลิกทะลุไปถึงหน้าต่างข้างหลังเอง (ต้องไม่ใส่ `WS_EX_TRANSPARENT`
    ไม่เช่นนั้นจะลูบหรือหยิบแมวไม่ได้)
- เมาส์บนตัวแมว:
  - ส่ง `world.Pointer(PointerAction.Down/Move/Up, x, y, isTouch)` เป็นพิกัด world
  - ตอนกดค้างให้ `SetCapture` ไว้ เพื่อให้ Move/Up ยังมาถึงขณะลากออกนอกหน้าต่าง
  - ผลที่ได้: แตะสั้นแมวจะร้อง, กดค้าง 0.45 วินาทีหรือเอาเมาส์ชี้ไว้ 0.5 วินาทีเป็นการลูบ, ลากเกิน 8 หน่วยคือหยิบแมวขึ้นมา
    และปล่อยระหว่างลากคือขว้าง
- ป้ายชื่อและกล่องคำพูดให้ WPF เป็นคนวาดข้อความเอง (ไลบรารีไม่วาดตัวอักษร):
  - `cat.Bubble` (มี `Text` และ `Alpha`)
  - `cat.ShowName` + `cat.Profile.Name`
  - ใช้ `cat.Box` (กรอบของตัวแมวใน world) เป็นตำแหน่งอ้างอิง

## พื้นผิวที่แมวเดินได้ (`SetSurfaces`)

| Kind | ที่มา |
|---|---|
| `Ground` | ไม่ต้องส่ง ไลบรารีใช้ขอบล่างของ `WorkArea` แต่ละจอเป็นพื้นให้เอง จอที่พื้นสูงเท่ากันและวางชิดกันจะต่อเป็นพื้นเดียว จอที่พื้นสูงต่างกัน แมวกระโดดข้ามไปมาเองได้ |
| `Window` | ขอบบนของหน้าต่างแอปที่มองเห็น ใช้ `DWMWA_EXTENDED_FRAME_BOUNDS` และข้ามหน้าต่างที่ย่อ ขยายเต็มจอ ถูก cloak เป็น tool window หรือเป็นหน้าต่างแมวเอง ถ้าขอบบนถูกหน้าต่างอื่นทับ ให้ตัดส่วนที่ถูกทับออก (หรือส่งเฉพาะช่วงที่ยาวที่สุดที่มองเห็น) |
| `Widget` / `Dock` / `Island` | ขอบบนของวิดเจ็ต Dock และ Island bar ของ Aura Desk |

- `Id` ต้องคงเดิมตลอดอายุพื้นผิวนั้น (สำหรับหน้าต่างใช้ HWND):
  - ถ้าหน้าต่าง**ย้ายที่**โดยกว้างเท่าเดิม แมวที่ยืนอยู่บนนั้นจะเลื่อนตามไปด้วย
  - ถ้า**ปิด**หรือหายไป แมวจะร่วงลงมา
  - ถ้า**หดจนแมวหลุดขอบ** แมวก็ร่วงเหมือนกัน
- พื้นผิวที่กว้างน้อยกว่า 40 หน่วยจะถูกข้าม
- ถ้าส่งพื้นผิว `Ground` มาเอง ไลบรารีจะใช้ชุดนั้นแทนพื้นที่คำนวณจาก WorkArea

## คำสั่ง (ผูกกับ Orbit, Island และถาด)

| ปุ่ม | เรียก |
|---|---|
| ให้อาหาร | `world.Feed()` หรือ `world.Feed(x)` เพื่อวางชามตรงตำแหน่ง x |
| ไหมพรม เปิด/ปิด | `world.ToggleYarn()` |
| เลเซอร์ เปิด/ปิด | `world.ToggleLaser()` จุดเลเซอร์จะวิ่งตามเคอร์เซอร์ วาดด้วย `Sprites.LaserDot()` ที่ `world.Laser.X/Y` |
| เรียกแมว | `world.Call()` |
| ซ่อนแมว | โฮสต์ซ่อนหน้าต่างและหยุดเรียก `Step` เอง |

ชาม (`Sprites.Bowl(world.Bowl.Food)`) และไหมพรม (`Sprites.Yarn(world.Yarn)`) เป็นภาพเล็ก ให้แสดงในหน้าต่าง layered เล็ก ๆ ของมันเอง

## เสียง (ปิดไว้ก่อนจนกว่าผู้ใช้จะเปิด เหมือนต้นแบบ)

```csharp
switch (e.Kind)
{
    case CatEventKind.Meow:      Play(SoundSynth.Meow(e.Pitch)); break;    // แคชตาม pitch ปัดเศษทีละ 0.05 ได้
    case CatEventKind.PurrStart: purr.PlayLooping(); break;                // purr = new SoundPlayer(new MemoryStream(SoundSynth.PurrLoop()))
    case CatEventKind.PurrStop:  purr.Stop(); break;
}
```

## การตั้งค่าและการเก็บข้อมูล

- โปรไฟล์ใช้ JSON คีย์เดียวกับต้นแบบ (`CatProfile.ToJson()` / `FromJson()` ซึ่งรับค่าแปลก ๆ ได้โดยไม่ล้ม)
  - แนะนำให้เก็บเป็น `{"cats":[...], "sel":0}` ที่ `%AppData%\AuraDesk\cats.json`
- หน้าตั้งค่าควรมีครบเหมือนต้นแบบ:
  - สไตล์ สายพันธุ์ (`CatProfile.Presets`) สีขน (`Coats`) ลาย สีต่าง ๆ แถบเลื่อนรูปร่าง
  - ปลอกคอ กระดิ่ง ผ้าพันคอ หมวก นิสัย 5 ด้าน ชื่อ
  - ปุ่มสุ่ม (`CatProfile.Random()`) ปุ่มรีเซ็ต และนำเข้า/ส่งออก JSON
- ตัวเลือกระดับโลก:
  - `world.Scale` ขนาดแมวทุกตัว
  - `world.FollowCursor` ให้แมวเดินตามเมาส์หรือไม่
  - `world.ReducedMotion` ให้ตั้งเป็น true เมื่อ Windows ปิดภาพเคลื่อนไหว (`SystemParameters.ClientAreaAnimation == false`)
  - `world.MaxJumpUp` ความสูงสูงสุดที่แมวจะเลือกกระโดดขึ้นเอง
- แนะนำให้มีแมวไม่เกิน `CatWorld.MaxCats` (4 ตัว) เหมือนต้นแบบ

## ประหยัดเครื่อง

- ถ้าแอปที่อยู่หน้าสุดเปิดเต็มจอ (`SHQueryUserNotificationState` คืนค่า `QUNS_BUSY`, `QUNS_RUNNING_D3D_FULL_SCREEN` หรือ `QUNS_PRESENTATION_MODE`)
  ให้ซ่อนแมวและหยุด `Step`
- เมื่อแมวทุกตัวนั่ง หมอบ หรือนอน และไม่มีของเล่นหรือเอฟเฟกต์ `world.SuggestedFps` จะลดเหลือ 20 ให้โฮสต์ลดเฟรมเรตตาม

## โมเดลแมว (แพ็ก .auracat)

แมวเปลี่ยนเป็นภาพเฟรม (sprite) ได้ทีละตัวผ่าน `CatProfile.Model` และ `world.Models`
- รูปแบบไฟล์ กติกาความปลอดภัย และ API: [../MODEL-PACK.md](../MODEL-PACK.md)
- งานฝั่ง Aura Desk: [../../PROMPT-CAT-MODELS.md](../../PROMPT-CAT-MODELS.md)
- สร้างภาพต้นแบบท่าทางและแพ็กตัวอย่างใหม่ด้วย `dotnet run --project tools/CatPet.Snapshots -- --guides <dir>` และ `-- --packs <dir>`

## ส่วนที่ต่างจากต้นแบบ

- รองรับหลายจอ และใช้ขอบหน้าต่างจริงเป็นพื้น เดิมใช้หน้าต่างจำลองในหน้าเว็บ
- กระโดดขึ้นเองได้สูงไม่เกิน `MaxJumpUp` (ค่าเริ่มต้น 600)
- แมวที่หน้าต่างหายจะ**ร่วงลงมา** (ต้นแบบวาร์ปลงพื้นทันที)
- ความเร็วตอนขว้างคำนวณจากประวัติเมาส์ 0.1 วินาทีล่าสุด
- แมวหลายตัวที่มากินข้าวพร้อมกันจะแยกกันไปคนละฝั่งชาม
- ภาพสูง 80 แถว (เดิม 72 แถว) เพื่อไม่ให้หางยาวโดนตัดตอนอุ้มแมว
- ภาพพิกเซลขยายด้วยจำนวนเต็ม จึงอาจใหญ่หรือเล็กลงได้ครึ่งพิกเซลศิลป์ เมื่อสเกลจอไม่ลงตัว เช่น 150%
