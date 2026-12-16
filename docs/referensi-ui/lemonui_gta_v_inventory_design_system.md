---
name: "Los Santos Tactical HUD"
description: "Sistem desain antarmuka mod inventory GTA V berbasis framework LemonUI dengan nuansa gelap taktis, kontras tinggi, dan keterbacaan instan di atas layar permainan."
---

## Overview

**Los Santos Tactical HUD** dirancang khusus untuk pemain GTA V Story Mode PC yang menggunakan mod LemonUI (ScriptHookVDotNet). Antarmuka ini memadukan struktur menu daftar klasik LemonUI yang familiar dengan panel grid item bergambar dan inspektor detail taktis.

Kepribadian visualnya tegas, fungsional, dan presisi—menghindari efek neon berlebihan agar tetap menyatu dengan estetika HUD Rockstar Games serta terbaca jelas di atas latar kota Los Santos.

## Colors

Palet warna menggunakan kombinasi **Charcoal Black** (`#121315` hingga `#343537`) dan **Vivid Pink** (`#FF4B88`) dengan polaritas gelap utama (`dark`) untuk hamparan HUD permainan.

- **Primary & Surface:** Permukaan hitam-abu bertingkat (`#0D0E10` hingga `#343537`) menjaga kontras teks tetap tajam tanpa silau hitam pekat.
- **Accent & Status:** `#FF4B88` dipakai untuk sorotan pilihan aktif, status terpasang, dan slot cepat; `#60E06C` dan `#FFB4AB` khusus untuk status pemulihan/aman dan peringatan/buang item.

```yaml
colors:
  accent: "#FF4B88"
  on-accent: "#1B000B"
  success: "#60E06C"
  on-success: "#002706"
  light:
    primary: "#B70054"
    on-primary: "#FFFFFF"
    primary-container: "#DA296C"
    on-primary-container: "#FFFBFF"
    secondary: "#A63361"
    on-secondary: "#FFFFFF"
    secondary-container: "#FC77A6"
    on-secondary-container: "#74043B"
    tertiary: "#006B20"
    on-tertiary: "#FFFFFF"
    tertiary-container: "#00872B"
    on-tertiary-container: "#F7FFF1"
    error: "#BA1A1A"
    on-error: "#FFFFFF"
    error-container: "#FFDAD6"
    on-error-container: "#93000A"
    background: "#FAF9FB"
    on-background: "#1B1C1E"
    surface: "#FAF9FB"
    surface-dim: "#DBD9DC"
    surface-bright: "#FAF9FB"
    surface-container-lowest: "#FFFFFF"
    surface-container-low: "#F5F3F6"
    surface-container: "#EFEDF0"
    surface-container-high: "#E9E7EA"
    surface-container-highest: "#E3E2E4"
    on-surface: "#1B1C1E"
    surface-variant: "#FFD9E0"
    on-surface-variant: "#5A4045"
    outline: "#8D6F75"
    outline-variant: "#E1BEC4"
  dark:
    primary: "#FFB1C2"
    on-primary: "#66002C"
    primary-container: "#FF4B88"
    on-primary-container: "#48001D"
    secondary: "#FFB1C7"
    on-secondary: "#650032"
    secondary-container: "#891B4B"
    on-secondary-container: "#FF9ABA"
    tertiary: "#60E06C"
    on-tertiary: "#00390D"
    tertiary-container: "#1BA73C"
    on-tertiary-container: "#002706"
    error: "#FFB4AB"
    on-error: "#690005"
    error-container: "#93000A"
    on-error-container: "#FFDAD6"
    background: "#121315"
    on-background: "#E3E2E4"
    surface: "#121315"
    surface-dim: "#121315"
    surface-bright: "#38393B"
    surface-container-lowest: "#0D0E10"
    surface-container-low: "#1B1C1E"
    surface-container: "#1F2022"
    surface-container-high: "#292A2C"
    surface-container-highest: "#343537"
    on-surface: "#E3E2E4"
    surface-variant: "#5A4045"
    on-surface-variant: "#E1BEC4"
    outline: "#A9898F"
    outline-variant: "#5A4045"
```

## Typography

Tipografi menggabungkan **Sofia Sans Semi Condensed** untuk judul banner dan nama item bergaya HUD taktis, **Yanone Kaffeesatz** untuk teks deskripsi ringkas, dan **Spline Sans Mono** untuk angka berat (`kg`), jumlah stok (`x5`), uang tunai (`$`), serta petunjuk tombol keyboard (`ENTER`, `X`, `1-4`).

```yaml
typography:
  display-lg:
    fontFamily: "Sofia Sans Semi Condensed"
    fontSize: 36px
    fontWeight: 700
    lineHeight: 40px
    letterSpacing: 0.5px
  display-lg-mobile:
    fontFamily: "Sofia Sans Semi Condensed"
    fontSize: 28px
    fontWeight: 700
    lineHeight: 32px
    letterSpacing: 0.25px
  headline-lg:
    fontFamily: "Sofia Sans Semi Condensed"
    fontSize: 24px
    fontWeight: 700
    lineHeight: 28px
    letterSpacing: 0.25px
  headline-md:
    fontFamily: "Sofia Sans Semi Condensed"
    fontSize: 20px
    fontWeight: 600
    lineHeight: 24px
    letterSpacing: 0px
  title-md:
    fontFamily: "Sofia Sans Semi Condensed"
    fontSize: 16px
    fontWeight: 600
    lineHeight: 20px
    letterSpacing: 0.1px
  body-md:
    fontFamily: "Yanone Kaffeesatz"
    fontSize: 18px
    fontWeight: 400
    lineHeight: 24px
    letterSpacing: 0.2px
  body-sm:
    fontFamily: "Yanone Kaffeesatz"
    fontSize: 15px
    fontWeight: 400
    lineHeight: 20px
    letterSpacing: 0.2px
  label-lg:
    fontFamily: "Sofia Sans Semi Condensed"
    fontSize: 14px
    fontWeight: 700
    lineHeight: 16px
    letterSpacing: 0.5px
  label-sm:
    fontFamily: "Spline Sans Mono"
    fontSize: 12px
    fontWeight: 500
    lineHeight: 16px
    letterSpacing: 0.4px
  mono-md:
    fontFamily: "Spline Sans Mono"
    fontSize: 14px
    fontWeight: 600
    lineHeight: 18px
    letterSpacing: 0px
```

## Layout & Spacing

Tata letak menggunakan **Hybrid Three-Column LemonUI HUD** pada viewport desktop (`1280px`) dengan kerapatan **Tactical Compact**:
1. Kolom kiri (`280px`): Banner klasik LemonUI (`INVENTORY`) dan daftar menu kategori vertikal dengan gaya seleksi khas NativeUI/LemonUI.
2. Kolom tengah (fleksibel): Grid slot item bergambar (`4 kolom` pada desktop) dengan indikator stok, berat, dan penanda slot cepat.
3. Kolom kanan (`320px`): Panel inspektor detail item, pratinjau besar, statistik taktis, serta tombol aksi cepat (Pakai, Slot Cepat, Jatuhkan).

Skala jarak berbasis kelipatan `4px` dengan padding panel `12px–16px` dan jarak antar slot grid `8px`.

```yaml
spacing:
  gutter-xs: 4px
  gutter-sm: 8px
  gutter-md: 12px
  gutter-lg: 16px
  gutter-xl: 24px
  section: 32px
  page-margin: 24px
```

## Elevation & Depth

Hierarki kedalaman dibangun melalui **Tonal Layers** dan **Low-Contrast Outlines** (`1px` garis tipis `outline-variant`) tanpa bayangan tebal. Panel luar menggunakan `surface-container-low` di atas latar gelap, slot item menggunakan `surface-container`, dan item yang sedang disorot menggunakan `surface-container-highest` dengan garis tepi aksen `#E5A93C`.

## Shapes

Bahasa bentuk menggunakan **Crisp HUD Chamfer**: sudut tajam `2px` untuk elemen mikro/badge dan `4px` untuk kartu slot serta tombol aksi, menjaga kesan presisi khas antarmuka game PC.

```yaml
rounded:
  sm: 2px
  DEFAULT: 4px
  md: 4px
  lg: 6px
  full: 9999px
```

## Motion & Micro-interaction

Gerakan bersifat instan dan mekanis (`100ms`) agar responsif saat pemain menavigasi menu menggunakan keyboard, controller, maupun mouse. Tidak ada animasi dekoratif yang berulang.

```yaml
motion:
  state-change:
    duration: 100ms
    delay: 0ms
    timingFunction: ease-out
  surface-enter:
    duration: 180ms
    delay: 0ms
    timingFunction: cubic-bezier(0.2, 0, 0, 1)
```

## Voice & Content Strategy

- **Bahasa & Nada:** Bahasa Indonesia yang ringkas, taktis, dan langsung pada fungsi (misalnya *"Pakai Armor"*, *"Jatuhkan 1x"*, *"Pasang ke Slot 1"*).
- **Kapitalisasi:** *Title Case* untuk nama item dan kategori (`Semua Item`, `Senjata`, `Perlengkapan`, `Konsumsi`, `Dokumen & Kunci`), *UPPERCASE* khusus untuk badge tombol keyboard (`ENTER`, `X`, `ESC`) dan banner utama LemonUI (`INVENTORY`).
- **Format Angka:** Gunakan `tabular-nums` untuk berat (`12.4 / 30.0 kg`), stok (`x4`), dan uang tunai (`$24,580`).

## Components

Component implementations live as individual HTML sticker sheet files in
`components/`. Each file contains the canonical, styled HTML components with
`<!-- COMPONENT: name -->` comment markers. Read each file before use.

- **Badge** → `@components/badge.html` — `badge-numeric`, `badge-dot`
- **Button** → `@components/button.html` — `button-primary`, `button-icon`, `button-with-icon`
- **Card** → `@components/card.html` — `card-elevated`, `card-action`, `card-interactive`, `card-interactive-2`
- **Tabs** → `@components/tabs.html` — `tabs-horizontal`, `tabs-with-icon`
