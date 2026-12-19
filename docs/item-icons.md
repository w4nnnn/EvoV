# Item Icons

Icon untuk item katalog (`src/EvoV/Inventory/items.json`) diambil dari [game-icons.net](https://game-icons.net/), lisensi **CC BY 3.0**.

**Atribusi wajib (CC BY 3.0):** setiap icon adalah karya penulisnya masing-masing (kolom *Author*). Atribusi harus mencantumkan nama author dan tautan ke game-icons.net, contoh: `Icon "glock" by skoll, dari game-icons.net (CC BY 3.0)`. Lihat juga lisensi lengkap di https://game-icons.net/about.html

File:
- PNG 128x128 transparan (aktif di build, 1:1 dengan `items.json`): `src/EvoV/Inventory/icons/<IconName>.png` (39 icon kustom + `cursor.png`)
- SVG sumber lama (putih, game-icons.net, arsip): `src/EvoV/Inventory/icons/svg/<IconName>.svg`
- PNG 128x128 transparan (arsip hasil proses dari `assets/download/`): `assets/icons/<IconName>.png`
- Field `IconName` di `items.json` = nama file tanpa ekstensi (tepat 39 item aktif, 1:1 dengan `assets/icons/`).

| Item (Name) | Label | Type | IconName | Icon game-icons.net | Author | Lisensi/Atribusi | URL | SVG |
|---|---|---|---|---|---|---|---|---|
| pistol | Pistol | weapon | `pistol` | glock | skoll | CC BY 3.0 | https://game-icons.net/1x1/skoll/glock.html | ![](../src/EvoV/Inventory/icons/svg/pistol.svg) |
| combatpistol | Combat Pistol | weapon | `combatpistol` | pistol-gun | John Colburn | CC BY 3.0 | https://game-icons.net/1x1/john-colburn/pistol-gun.html | ![](../src/EvoV/Inventory/icons/svg/combatpistol.svg) |
| microsmg | Micro SMG | weapon | `microsmg` | uzi | Delapouite | CC BY 3.0 | https://game-icons.net/1x1/delapouite/uzi.html | ![](../src/EvoV/Inventory/icons/svg/microsmg.svg) |
| carbine | Carbine Rifle | weapon | `carbine` | rifle | sbed | CC BY 3.0 | https://game-icons.net/1x1/sbed/rifle.html | ![](../src/EvoV/Inventory/icons/svg/carbine.svg) |
| pumpshotgun | Pump Shotgun | weapon | `pumpshotgun` | shotgun | sbed | CC BY 3.0 | https://game-icons.net/1x1/sbed/shotgun.html | ![](../src/EvoV/Inventory/icons/svg/pumpshotgun.svg) |
| ammo_pistol | Pistol Ammo | ammo | `ammo_pistol` | bullets | lorc | CC BY 3.0 | https://game-icons.net/1x1/lorc/bullets.html | ![](../src/EvoV/Inventory/icons/svg/ammo_pistol.svg) |
| ammo_rifle | Rifle Ammo | ammo | `ammo_rifle` | machine-gun-magazine | Delapouite | CC BY 3.0 | https://game-icons.net/1x1/delapouite/machine-gun-magazine.html | ![](../src/EvoV/Inventory/icons/svg/ammo_rifle.svg) |
| water | Bottled Water | consumable | `water` | water-bottle | Delapouite | CC BY 3.0 | https://game-icons.net/1x1/delapouite/water-bottle.html | ![](../src/EvoV/Inventory/icons/svg/water.svg) |
| sandwich | Sandwich | consumable | `sandwich` | sandwich | Delapouite | CC BY 3.0 | https://game-icons.net/1x1/delapouite/sandwich.html | ![](../src/EvoV/Inventory/icons/svg/sandwich.svg) |
| bandage | Bandage | consumable | `bandage` | bandage-roll | lorc | CC BY 3.0 | https://game-icons.net/1x1/lorc/bandage-roll.html | ![](../src/EvoV/Inventory/icons/svg/bandage.svg) |
| armor | Body Armor | consumable | `armor` | armor-vest | lorc | CC BY 3.0 | https://game-icons.net/1x1/lorc/armor-vest.html | ![](../src/EvoV/Inventory/icons/svg/armor.svg) |
| lockpick | Lockpick | item | `lockpick` | lockpicks | Delapouite | CC BY 3.0 | https://game-icons.net/1x1/delapouite/lockpicks.html | ![](../src/EvoV/Inventory/icons/svg/lockpick.svg) |
| radio | Handheld Radio | item | `radio` | walkie-talkie | Delapouite | CC BY 3.0 | https://game-icons.net/1x1/delapouite/walkie-talkie.html | ![](../src/EvoV/Inventory/icons/svg/radio.svg) |
| medkit | Medkit | consumable | `medkit` | medical-pack | sbed | CC BY 3.0 | https://game-icons.net/1x1/sbed/medical-pack.html | ![](../src/EvoV/Inventory/icons/svg/medkit.svg) |
| firstaid | First Aid Kit | consumable | `firstaid` | first-aid-kit | Delapouite | CC BY 3.0 | https://game-icons.net/1x1/delapouite/first-aid-kit.html | ![](../src/EvoV/Inventory/icons/svg/firstaid.svg) |
| cola | eCola | consumable | `cola` | soda-can | Guard13007 | CC BY 3.0 | https://game-icons.net/1x1/guard13007/soda-can.html | ![](../src/EvoV/Inventory/icons/svg/cola.svg) |
| coffee | Coffee | consumable | `coffee` | coffee-mug | lorc | CC BY 3.0 | https://game-icons.net/1x1/lorc/coffee-mug.html | ![](../src/EvoV/Inventory/icons/svg/coffee.svg) |
| snack_candy | Candy Bar | consumable | `snack_candy` | chocolate-bar | Rihlsul | CC BY 3.0 | https://game-icons.net/1x1/rihlsul/chocolate-bar.html | ![](../src/EvoV/Inventory/icons/svg/snack_candy.svg) |
| armor_heavy | Heavy Armor | consumable | `armor_heavy` | kevlar-vest | skoll | CC BY 3.0 | https://game-icons.net/1x1/skoll/kevlar-vest.html | ![](../src/EvoV/Inventory/icons/svg/armor_heavy.svg) |

## Icon yang TIDAK ditemukan di game-icons.net

(tidak ada - semua 19 item berhasil dipetakan ke icon game-icons.net)

## Aset Icon Kustom (`assets/icons/`)

Diproses dari 39 file mentah `2048x2048` RGBA di `assets/download/` (total 173,54 MB) menjadi PNG `128x128` RGBA transparan teroptimasi di `assets/icons/` (total 547,0 KB), lalu seluruhnya telah disalin ke `src/EvoV/Inventory/icons/` dan didaftarkan di `src/EvoV/Inventory/items.json`:
- **Pembersihan alpha:** piksel noise latar (`alpha <= 10`) dibersihkan ke transparan penuh.
- **Crop & padding seragam:** dipotong ke *bounding box* konten, diskalakan proporsional dengan filter `LANCZOS` agar sisi terpanjang maksimal `112px`, lalu dipusatkan pada kanvas `128x128` (margin minimum `8px` di setiap sisi).
- **Kompresi:** PNG teroptimasi (`optimize=True`, `compress_level=9`).

| IconName | Item (`Name`) | Kategori | Dimensi | Ukuran | Status | Preview |
|---|---|---|---|---|---|---|
| `ammo_pistol` | `ammo_pistol` | ammo | 128x128 | 16.3 KB | aktif (diperbarui) | ![](../assets/icons/ammo_pistol.png) |
| `ammo_rifle` | `ammo_rifle` | ammo | 128x128 | 20.4 KB | aktif (diperbarui) | ![](../assets/icons/ammo_rifle.png) |
| `ammo_shotgun` | `ammo_shotgun` | ammo | 128x128 | 17.2 KB | aktif (baru) | ![](../assets/icons/ammo_shotgun.png) |
| `ammo_smg` | `ammo_smg` | ammo | 128x128 | 17.6 KB | aktif (baru) | ![](../assets/icons/ammo_smg.png) |
| `apartment_key` | `apartment_key` | item | 128x128 | 11.6 KB | aktif (baru) | ![](../assets/icons/apartment_key.png) |
| `armor` | `armor` | consumable | 128x128 | 18.0 KB | aktif (diperbarui) | ![](../assets/icons/armor.png) |
| `bandage` | `bandage` | consumable | 128x128 | 17.5 KB | aktif (diperbarui) | ![](../assets/icons/bandage.png) |
| `briefcase` | `briefcase` | item | 128x128 | 17.3 KB | aktif (baru) | ![](../assets/icons/briefcase.png) |
| `burger` | `burger` | consumable | 128x128 | 20.2 KB | aktif (baru) | ![](../assets/icons/burger.png) |
| `business_keycard` | `business_keycard` | item | 128x128 | 11.9 KB | aktif (baru) | ![](../assets/icons/business_keycard.png) |
| `car_key` | `car_key` | item | 128x128 | 18.0 KB | aktif (baru) | ![](../assets/icons/car_key.png) |
| `cargo_box` | `cargo_box` | item | 128x128 | 16.9 KB | aktif (baru) | ![](../assets/icons/cargo_box.png) |
| `cash` | `cash` | item | 128x128 | 16.4 KB | aktif (baru) | ![](../assets/icons/cash.png) |
| `coffee` | `coffee` | consumable | 128x128 | 14.0 KB | aktif (diperbarui) | ![](../assets/icons/coffee.png) |
| `dirty_money` | `dirty_money` | item | 128x128 | 20.1 KB | aktif (baru) | ![](../assets/icons/dirty_money.png) |
| `energy_drink` | `energy_drink` | consumable | 128x128 | 12.7 KB | aktif (baru) | ![](../assets/icons/energy_drink.png) |
| `handcuffs` | `handcuffs` | item | 128x128 | 11.6 KB | aktif (baru) | ![](../assets/icons/handcuffs.png) |
| `id_card` | `id_card` | item | 128x128 | 16.3 KB | aktif (baru) | ![](../assets/icons/id_card.png) |
| `jerrycan` | `jerrycan` | item | 128x128 | 15.2 KB | aktif (baru) | ![](../assets/icons/jerrycan.png) |
| `lockpick` | `lockpick` | item | 128x128 | 16.0 KB | aktif (diperbarui) | ![](../assets/icons/lockpick.png) |
| `medkit` | `medkit` | consumable | 128x128 | 19.1 KB | aktif (diperbarui) | ![](../assets/icons/medkit.png) |
| `painkillers` | `painkillers` | consumable | 128x128 | 14.0 KB | aktif (baru) | ![](../assets/icons/painkillers.png) |
| `phone` | `phone` | item | 128x128 | 9.6 KB | aktif (baru) | ![](../assets/icons/phone.png) |
| `radio` | `radio` | item | 128x128 | 12.1 KB | aktif (diperbarui) | ![](../assets/icons/radio.png) |
| `repair_kit` | `repair_kit` | item | 128x128 | 18.5 KB | aktif (baru) | ![](../assets/icons/repair_kit.png) |
| `snack` | `snack` | consumable | 128x128 | 12.6 KB | aktif (baru) | ![](../assets/icons/snack.png) |
| `water` | `water` | consumable | 128x128 | 12.0 KB | aktif (diperbarui) | ![](../assets/icons/water.png) |
| `weapon_assaultrifle` | `assaultrifle` | weapon | 128x128 | 8.3 KB | aktif (baru) | ![](../assets/icons/weapon_assaultrifle.png) |
| `weapon_bat` | `bat` | weapon | 128x128 | 8.1 KB | aktif (baru) | ![](../assets/icons/weapon_bat.png) |
| `weapon_carbinerifle` | `carbine` | weapon | 128x128 | 9.3 KB | aktif (diperbarui) | ![](../assets/icons/weapon_carbinerifle.png) |
| `weapon_crowbar` | `crowbar` | weapon | 128x128 | 6.4 KB | aktif (baru) | ![](../assets/icons/weapon_crowbar.png) |
| `weapon_flashlight` | `flashlight` | weapon | 128x128 | 10.9 KB | aktif (baru) | ![](../assets/icons/weapon_flashlight.png) |
| `weapon_knife` | `knife` | weapon | 128x128 | 10.4 KB | aktif (baru) | ![](../assets/icons/weapon_knife.png) |
| `weapon_microsmg` | `microsmg` | weapon | 128x128 | 13.7 KB | aktif (diperbarui) | ![](../assets/icons/weapon_microsmg.png) |
| `weapon_pistol` | `pistol` | weapon | 128x128 | 15.4 KB | aktif (diperbarui) | ![](../assets/icons/weapon_pistol.png) |
| `weapon_pumpshotgun` | `pumpshotgun` | weapon | 128x128 | 6.3 KB | aktif (diperbarui) | ![](../assets/icons/weapon_pumpshotgun.png) |
| `weapon_smg` | `smg` | weapon | 128x128 | 11.3 KB | aktif (baru) | ![](../assets/icons/weapon_smg.png) |
| `weapon_sniperrifle` | `sniperrifle` | weapon | 128x128 | 7.9 KB | aktif (baru) | ![](../assets/icons/weapon_sniperrifle.png) |
| `weapon_stungun` | `stungun` | weapon | 128x128 | 15.5 KB | aktif (baru) | ![](../assets/icons/weapon_stungun.png) |

**Katalog 1:1:** Seluruh 39 item aktif di `src/EvoV/Inventory/items.json` (serta fallback `ItemDefCatalog.cs`) kini berpasangan tepat 1:1 dengan 39 icon di `assets/icons/` dan `src/EvoV/Inventory/icons/` (6 item lama yang tidak punya aset khusus — `combatpistol`, `sandwich`, `firstaid`, `cola`, `snack_candy`, `armor_heavy` — telah dipangkas). Overlay kursor `src/EvoV/Inventory/icons/cursor.png` juga ditambahkan agar kursor mouse tetap dirender di atas `CustomSprite` icon.

## SVG Source

Sumber SVG (putih, 512x512) untuk setiap icon, isi file apa adanya. Path: `src/EvoV/Inventory/icons/svg/<IconName>.svg`.

<details>
<summary>pistol.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M55.505 435.172h91.88v-16.518h-91.88zm265.317-173.437v-49.326l16.518-.795v66.639H218.618c2.158-5.162 4.316-11.356 6.442-16.518zM466.385 76.828l14.949 9.405h-14.949zm-387.136.114h15.486v9.291H79.249zm179.982 138.45c.207 9.374 2.468 21.442 10.592 32.458-9.952-2.065-22.712-14.03-30.61-22.444 1.353-3.407 2.602-6.504 3.697-9.219zm-134.558-63.088v-49.553h16.518v49.553zm66.071 0v-49.553h16.518v49.553zm-120.786 0v-49.553h38.198v49.553zm87.75 0v-49.553h16.519v49.553zM96.49 217.488c.413-12.389-14.608-33.335-30.899-33.335-20.977 0-11.593-8.104-1.331-15.33H486V187.9l-254.312 12.285c-4.976 11.625-22.712 56.976-36.39 92.149l4.779 10.324-9.477 1.858c-3.49 9.033-11.5 29.69-14.856 38.414l3.645 9.797-8.26 2.953c-12.388 32.313-17.55 46.456-17.55 46.456H53.44S26 393.216 26 385.216c-.124-43.99 69.292-131.74 70.49-167.728zM223.78 102.75H486v49.553H223.78z"/></svg>
```
</details>

<details>
<summary>combatpistol.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M79.238 115.768l-28.51 67.863h406.15l-.273-67.862h-263.83v55.605h-15v-55.605h-16.68v55.605H146.1v-55.605h-17.434v55.605h-15v-55.605H79.238zm387.834 15.96v40.66h18.688v-40.66h-18.688zM56.768 198.63l20.566 32.015L28.894 406.5l101.68 7.174 21.54-97.996h115.74l14.664-80.252 174.55-3.873-.13-32.922H56.767zM263.44 235.85l-11.17 61.142h-96.05l12.98-59.05 12.53-.278-2.224 35.5 14.262 13.576 1.003-33.65 24.69-16.264 43.98-.976z"/></svg>
```
</details>

<details>
<summary>microsmg.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M400.29 24v32h10v35.666h24.626c.193 18.416-.062 35.84 0 52.85H410.29V152h-45.936l5.986-11.975L376.854 127H70.62v17.355L88.06 152H26.29V56h16V40l16-16h32v32h224c8.472-7.114 5.74-20.712 6-32h10v32h22c10.133-11.125 18.67-31.843 32-32zM336 81H112v18h224zm149.533 23l.176 27.523h-32.706V104zM347.73 145l-7 14H140.022l-35-14zm3.79 32c-.076 2.743-.207 5.814-.448 9.104-.786 10.733-2.02 23.154-7.87 33-6.42 10.813-17.17 17.783-28.052 21.43-14.33 4.8-31.26 6.012-46.304-.22-7.23-2.994-13.278-8.29-18.555-13.86V344h-120c2.114-46.595 6.846-96 32.833-144-6.875-7.313-12.83-15.085-18.502-23h105.67v21.45c1.643 2.234 4.083 5.428 7.6 9.517 5.91 6.875 14.058 14.15 17.844 15.72 9.593 3.972 22.743 3.45 33.698-.22 7.47-2.503 14.832-7.723 18.295-13.553 2.368-3.988 4.684-15.443 5.394-25.127.22-2.99.272-5.405.323-7.787zm-59.25 0c-8.867 15.22.87 22.81 13.966 33.29-26.754-6.708-34.985-15.372-30.556-33.29zM230 231h-48v18h48zm0 40h-64v18h64zm0 40h-73.482v18H230zm20.29 51v126h-64V362z"/></svg>
```
</details>

<details>
<summary>carbine.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M256 16S136 76 136 226v120c0 30 0 30 30 30h180c30 0 30 0 30-30V226C376 76 256 16 256 16zm0 75s60 30 60 135v60H196v-60c0-105 60-135 60-135zM148.63 420.998A12.632 12.632 0 0 0 136 433.63v49.737a12.632 12.632 0 0 0 12.63 12.63h214.74a12.632 12.632 0 0 0 12.63-12.63V433.63A12.632 12.632 0 0 0 363.37 421H148.63z"/></svg>
```
</details>

<details>
<summary>pumpshotgun.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M160.72 16C136 16.11 136 17.875 136 46v300c0 30 0 30 30 30h180c30 0 30 0 30-30V46c0-30 0-30-30-30H166c-1.875 0-3.633-.007-5.28 0zM196 76h120v210H196V76zm-46.656 345A13.333 13.333 0 0 0 136 434.344v48.312A13.333 13.333 0 0 0 149.344 496h213.312A13.333 13.333 0 0 0 376 482.656v-48.312A13.333 13.333 0 0 0 362.656 421H149.344z"/></svg>
```
</details>

<details>
<summary>ammo_pistol.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M162.322 17.943l-28.316 105.682 18.053 4.838 4.194-15.654 169.764 45.487 11.28-42.088-169.872-45.105 4.838-18.052 169.87 45.103 4.038-15.066L176.404 37.6l3.97-14.82-18.052-4.837zM361.336 98.7l-14.453 53.943c53.99 13.97 102.986 20.59 150.95 10.964-37.1-32.648-82.453-50.034-136.497-64.906zM128.676 145l-41.82 101.104 17.27 7.142 6.216-15.023L272.75 305.4l16.36-39.556-162.43-67.12 7.142-17.27 162.432 67.118 6.254-15.12-162.406-67.18 5.843-14.13-17.27-7.142zm186.818 105.95l-21.344 51.605c51.717 20.872 99.435 33.81 148.24 30.502-32.538-37.196-75.244-60.332-126.896-82.106zM77.107 266.067l-54.705 94.752 16.186 9.346 8.133-14.086 152.23 87.893 20.472-35.452L66.988 320.97l9.344-16.183 152.434 87.545 9.117-15.79L85.65 288.647l7.643-13.238-16.186-9.344zM248.46 395.594l-27.92 48.363c48.526 27.46 94.13 46.532 142.942 49.647-27.38-41.132-66.678-69.662-115.02-98.01z"/></svg>
```
</details>

<details>
<summary>ammo_rifle.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M146.8 41c-.2 10.26-.6 20.25-1.3 30h175.3c.3-9.83.4-19.82.2-30H146.8zM144 89C131.1 214.5 76.78 297.9 21.96 367.2L137.3 482.6C239.3 357.1 310.3 244.5 320 89h-29.2c-2.2 49-22 109.8-48.6 168.7-26.9 59.5-60.9 117-92.2 157.6l-12.8-12.8c29.7-39.1 62.7-94.9 88.6-152.2 25.9-57.4 44.7-116.6 47-161.3h-30c-2.2 49-22 109.8-48.6 168.7-21.2 46.9-46.8 92.6-72.1 129.7l-12.9-13c23.9-35.6 48.4-79.4 68.6-124.1 25.9-57.4 44.7-116.6 47-161.3h-30c-2.2 49-22 109.8-48.6 168.7-15.9 35.3-34.3 69.8-53.2 100.5l-13.1-13.1c17.6-29.2 35-61.7 49.9-94.8 25.9-57.4 44.7-116.6 47-161.3H144zm192 149c-1 2.4-2.1 5.2-3.2 8.7-3.5 11.3-7 27.1-10 43-4 21.3-6.9 41.8-8.5 53.3h43.4c-1.6-11.5-4.5-32-8.5-53.3-3-15.9-6.5-31.7-10-43-1.1-3.5-2.2-6.3-3.2-8.7zm64 0c-1 2.4-2.1 5.2-3.2 8.7-3.5 11.3-7 27.1-10 43-4 21.3-6.9 41.8-8.5 53.3h43.4c-1.6-11.5-4.5-32-8.5-53.3-3-15.9-6.5-31.7-10-43-1.1-3.5-2.2-6.3-3.2-8.7zm64 0c-1 2.4-2.1 5.2-3.2 8.7-3.5 11.3-7 27.1-10 43-4 21.3-6.9 41.8-8.5 53.3h43.4c-1.6-11.5-4.5-32-8.5-53.3-3-15.9-6.5-31.7-10-43-1.1-3.5-2.2-6.3-3.2-8.7zM313 361v126h46V361h-46zm64 0v126h46V361h-46zm64 0v126h46V361h-46z"/></svg>
```
</details>

<details>
<summary>water.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M121.4 33v30h78.1V33zm11 48c-16.4 16.58-42.95 46.2-42.95 71v39H231.5v-39c0-24.8-26.5-54.42-43-71zM89.45 209v16H231.5v-16zm0 34v16H231.5v-16zm0 34v16H231.5v-16zm0 34v170.2c43.05 12.7 98.95 12.7 142.05 0V311zm224.85 34l14.3 142H345l-6.9-118.5 18-1L363 487h45.3l14.3-142z"/></svg>
```
</details>

<details>
<summary>sandwich.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M441.6 47.65c-5.8 0-12.1.65-18.9 1.92-20.9 3.87-46.1 13.56-73.2 27.53-5.7 2.93-11.5 6.04-17.3 9.33 11.4 3.5 22.9 7.26 32.7 11.65 8.8 3.82 16.4 8.12 21.9 14.42 5.5 6.4 7.7 16.7 3.5 25.3-2.8 5.7-7.4 7-11.4 8.1-4.1 1-8.6 1.5-13.7 1.7-10.3.5-23.3-.2-37.5-1.6-23.2-2.2-49.6-6.2-71.3-10.5-13.6 9.8-27.2 20.1-40.7 30.8 11.3 3.6 21.9 8.3 31.1 13.6 10.4 6 18.9 12.5 24.5 19.9 2.8 3.8 5 7.9 5.5 12.8.5 5-1.4 10.6-5.1 14.3-8.1 8.3-19.4 8.6-32.3 8.4-12.8-.1-27.7-2.1-42.5-4.7-16.5-3-32.3-6.6-44.7-9.8-16.3 14.9-31.6 29.9-45.8 44.5 9.6 3.7 20 8.5 29.3 13.6 8 4.4 15.1 8.9 20.4 14 2.7 2.5 5 5.1 6.6 8.7 1.6 3.6 2 9-.4 13.2v.1c-2.7 4.5-6.5 6.2-10.2 7.6-3.6 1.4-7.7 2.4-12.3 3.1-9.2 1.5-20.2 2.2-31.8 2.4-19.55.3-39.81-.9-53.58-3.1-3.33 4.4-6.47 8.6-9.37 12.8-14.01 20.1-22.6 37.6-24.54 48.7-.97 5.6-.34 9.1.81 11.2 1.14 2.1 2.91 3.7 7.74 5 9.18 2.3 24.81.5 44.11-6.3s42.23-18 67.03-32.5c49.6-29 106.6-70.7 159.1-114.6 52.5-43.9 100.5-90 132.2-127.6 15.8-18.8 27.6-35.45 33.6-47.93 3-6.25 4.5-11.42 4.8-14.71.2-2.78-.1-3.68-.7-4.36-6.5-4.27-14.9-6.64-25.1-6.92h-2.5zM311.1 98.83c-11.2 6.87-22.6 14.27-34.1 22.07 17.1 3 35.8 5.6 52.5 7.2 13.7 1.3 26.1 1.9 34.9 1.5 4.4-.2 7.9-.6 9.8-1.1.6-.2.5-.2.7-.3.5-1.5.1-1.9-1.7-3.9-2.3-2.7-8-6.4-15.6-9.8-12.6-5.6-30.1-10.7-46.5-15.67zm159.3 1.47c-6.8 10.1-15.3 21.2-25.2 32.9-10.8 12.8-23.3 26.4-37.1 40.6 9.1.4 19.1-.4 29.3-2.9 18.2-4.5 33.5-13.3 43.1-23 9.5-9.8 13-19.7 10.9-28.2-2-8.2-9.1-15.2-21-19.4zm-272.1 80.2c-7 5.8-13.9 11.6-20.7 17.5-3.1 2.7-6.2 5.4-9.3 8.2 9.8 2.3 20.8 4.7 31.8 6.7 14.2 2.5 28.4 4.3 39.6 4.4 11.1.2 18.8-2.7 19.2-3-.1-.4-.5-1.7-2-3.7-3-4.1-10-9.9-19.1-15-11.1-6.4-25.4-12-39.5-15.1zm193.6 9.4c-19.9 19.5-42 39.7-65.2 59.6 5.3.8 10.9 1.3 16.7 1.3 18.8 0 35.7-4.9 47.3-12.1 11.6-7.2 17.3-16 17.3-24.8 0-8.5-5.3-16.9-16.1-24zm87.6.7c-2.5 2.5-5.1 5.1-8 7.5-60.4 51.1-133.4 117.2-206.9 169.2-72.4 51.3-145.3 89.7-209.52 84.4 6.98 5.1 14.36 8.2 21.77 10.1 18.94 5 38.55 1.5 49.75-1.7 80.8-23.3 166.8-80.4 233.1-134.6 33.1-27.1 61.3-53.4 81.5-74.3 10.1-10.4 18.2-19.4 23.9-26.4 5.7-6.9 8.9-13.2 8.7-12.3 2.3-7.8 4.2-15.1 5.7-21.9zm-170.1 73.5c-22.9 19.2-46.6 37.9-70.3 55.4 5.4.7 11 1.1 16.8 1.1 20.2 0 38.4-4.7 50.8-11.7 12.4-7 18.3-15.4 18.3-23.2 0-7.2-5-14.9-15.6-21.6zM92.8 279.7c-9.06 9.8-17.47 19.3-25.14 28.6 11.51 1.1 26.35 1.8 40.14 1.7 11-.2 21.4-.9 29.1-2.1 3-.5 5.2-1.2 7-1.7-.1-.2 0-.1-.1-.2-3.3-3.2-9.5-7.4-16.8-11.4-10.7-5.9-23.9-11.5-34.2-14.9zm120.7 58.2c-22 15.4-43.6 29.4-64.2 41.4-6.3 3.7-12.4 7.1-18.5 10.4 8.1 1.8 17.1 2.8 26.4 2.8 20.2 0 38.4-4.7 50.8-11.7 12.4-7 18.3-15.4 18.3-23.2 0-6.5-4.2-13.5-12.8-19.7zm-109.9 65.4c-8.54 3.9-16.71 7.3-24.48 10-19.44 6.8-36.52 10.2-51.14 7.4 1 1 2.09 1.9 3.29 2.8 7.44 5.6 18.33 9.3 30.54 9.3s23.1-3.7 30.54-9.3c7.42-5.5 11.25-12.3 11.25-19.5z"/></svg>
```
</details>

<details>
<summary>bandage.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M127.188 18.313c-8.222 0-16.5 3.85-25.032 12.437-8.533 8.587-16.84 21.775-23.875 38.5-14.066 33.45-23.093 80.826-23.093 133.156 0 52.33 9.027 99.706 23.094 133.156 7.035 16.726 15.343 29.914 23.876 38.5 8.533 8.587 16.81 12.47 25.03 12.47v-.094l94.376-.313c-18.79-47.396-26.065-99.457-23.562-153.25 3.1-66.628-19.302-124.256-39.97-144.03-5.878-5.628-10.952-7.44-15.655-7.314-4.703.126-9.867 2.34-15.563 7.97-11.39 11.257-22.954 36.056-28.312 72.22-4.08 27.54-3.72 58.607.53 84.874 4.254 26.267 13.205 47.6 21.814 55.25 3.035 2.697 5.07 3.17 6.937 3.03 1.87-.14 4.35-1.137 7.44-4.343 5.937-6.163 12.586-20.27 15.75-41-.034.033-.062.064-.095.095 1.357-6.102 2.156-13.236 2.156-20.906 0-22.24-6.582-40.282-14.686-40.282-7.717 0-14.007 16.364-14.594 37.125-1.525-7.025-2.406-14.984-2.406-23.438 0-28.282 9.638-51.22 21.53-51.22 3.08 0 6.008 1.545 8.657 4.314.024.018.042.042.064.06 10.234 8.79 14.545 23.184 17.375 39.69 2.92 17.036 3.31 36.562.874 54.56-3.327 24.59-10.434 42.807-21.188 53.97-5.377 5.58-12.07 9.44-19.5 10-7.43.56-14.833-2.46-20.72-7.688-15.272-13.57-23.25-37.857-27.842-66.218-4.592-28.362-4.96-60.907-.563-90.594 5.727-38.64 17.375-66.752 33.626-82.813 8.126-8.03 17.88-13.068 28.25-13.343 10.37-.276 20.508 4.343 29.03 12.5 28.06 26.85 49.026 87.37 45.72 158.406-2.993 64.328 8.4 124.96 37.25 177.563 9.598 16.877 21.162 32.794 34.656 47.437.095.103.187.21.282.313l33.03 36.875 13.907-12.5-8.53-9.5 13.594-12.063-14.813-16.656c6.013-2.02 12.352-3.612 18.94-4.97 1.095 1.165 2.424 2.65 4.06 4.438 3.54 3.866 8.06 8.854 12.47 13.78 8.82 9.854 17.28 19.438 17.28 19.438l14-12.375s-8.506-9.59-17.374-19.5c-2.563-2.863-5.104-5.673-7.53-8.374.135.076.205.11.343.188 5.966 3.335 13.645 7.65 21.217 11.937 15.145 8.573 29.875 16.97 29.875 16.97l8.844-15.53c13.01 7.373 26.22 14.874 26.22 14.874l9.28-16.25s-14.762-8.41-29.937-17c-4.854-2.747-9.15-5.17-13.626-7.688 4.505-1.526 8.917-3.26 13.22-5.28l52.217 1.843.626-18.69L456.97 402c-49.716-10.47-87.035-74.35-88.69-145.563 2.41-17.077 3.72-35.217 3.72-54.03 0-51.184-9.69-97.434-24.875-130.532-15.143-33.01-35.198-51.554-54.375-52.938l-165.563-.53v-.095z"/></svg>
```
</details>

<details>
<summary>armor.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M260.22 21.75c-35.407 0-63.024 5.19-82.345 12.844-9.66 3.827-17.072 8.22-22.78 13.437-2.856 2.61-5.355 5.53-7.126 8.75-20.707 18.986-35.955 48.755-45.845 81.72-9.45 31.5-13.837 66.035-11.47 97.563-1.78 22.768 10.688 55.117 24.97 81.03l.063.126.03.03c33.913 34.964 83.458 60.827 135.313 67.563V129.625c3.036.106 6.094.188 9.19.188 3.204 0 6.36-.088 9.5-.22v254.97c61.97-8.614 120.527-44.526 152.592-90.188 6.31-18.61 9.023-38.46 7.344-54.875 2.966-32.438-1.393-68.354-11.187-101-9.96-33.2-25.327-63.16-46.25-82.125-1.754-3.06-4.144-5.847-6.876-8.344-5.71-5.217-13.12-9.61-22.78-13.436-19.323-7.653-46.94-12.844-82.345-12.844zm0 18.688c33.573 0 59.057 5.236 75.342 11.687 8.143 3.224 14.168 6.298 17.5 9.344 3.333 3.043 3.5 5.482 3.5 5.843 0 10.54-8.305 21.148-25.687 29.78-17.382 8.633-42.673 14.032-70.656 14.032-28.098 0-53.343-5.08-70.658-13.438-17.314-8.355-25.718-18.457-25.718-30.374 0-.36.76-2.8 4.094-5.844 3.332-3.047 8.794-6.12 16.937-9.345 16.285-6.45 41.77-11.688 75.344-11.688zm111.374 43.25c11.81 15.68 21.998 36.85 29 60.187 7.59 25.3 11.598 53.038 11.22 78.625-16.25-13.403-28.542-34.667-36.627-57.406-8.665-24.372-12.573-51-8.03-73.844 1.744-2.406 3.22-4.942 4.437-7.563zm-222.875.374c.568 1.294 1.18 2.57 1.874 3.813 5.502 25.973.96 54.837-8.875 80.25-7.943 20.52-19.176 39.02-32.97 51.75-.08-24.852 3.918-51.563 11.25-76 6.946-23.153 17.027-44.17 28.72-59.813zm242.06 269.344c-36.57 28.03-82.68 46.99-130.56 51.063l-.783.06-.812-.06c-47.334-4.036-92.797-22.698-129.125-50.19-.956 3.05-1.438 6.11-1.438 9.158 0 15.545 12.548 31.48 36.438 43.937 23.89 12.458 58.006 20.563 95.78 20.563 37.777 0 71.893-8.105 95.783-20.563 23.89-12.458 36.437-28.392 36.437-43.938 0-3.338-.573-6.697-1.72-10.03zm-275.655 33.28c-17.37 12.854-26.563 27.47-26.563 41.845 0 11.535 10.293 29.294 26.157 43.095 14.044 12.22 31.883 21.216 47.31 23.125 9.7-22.68 20.252-41.555 31.657-56.438-13.913-3.702-26.666-8.546-37.843-14.375-18.425-9.608-33.094-22.287-40.72-37.25zm290.28.095c-7.636 14.925-22.297 27.568-40.686 37.158-11.228 5.854-24.048 10.697-38.033 14.406 11.398 14.872 21.96 33.744 31.657 56.375 14.686-1.997 32.556-10.938 46.72-23.095 16.113-13.833 26.748-31.68 26.748-43.094 0-14.332-9.13-28.923-26.406-41.75z"/></svg>
```
</details>

<details>
<summary>lockpick.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M256 22.98v18c8.4 0 12.5-.14 15.3 2.63 2.9 2.77 7.2 12.37 7.7 36.55V247h18V79.81c.8-17.14-3-38.58-13.1-49.07-6.7-6.52-14.8-7.62-21.6-7.76H256zM448 23c-13.7 0-25 11.3-25 25 0 6.78 2.8 12.96 7.2 17.49-.4.67-.9 1.36-1.3 2.06-3.9 6.7-5.9 14.96-5.9 23.97 0 8.98 2 17.28 5.9 23.98 2.4 4.1 5.8 7.9 10.1 10.2v118.4c3-.7 6-1.1 9-1.1s6 .4 9 1.1V125.7c4.3-2.3 7.7-6.1 10.1-10.2 3.9-6.7 5.9-15 5.9-23.98 0-9.01-2-17.27-5.9-23.97-.4-.7-.9-1.39-1.3-2.06 4.4-4.53 7.2-10.71 7.2-17.49 0-13.7-11.3-25-25-25zm-68 .95L331.9 48l32 16-27.1 13.54L359 99.73V215h18V92.27l-9.8-9.8L404.1 64l-32-16 15.9-7.95-8-16.1zM119 24v223h18V64l-18-40zm64 31v50h16v161.4l18-9V105h16V55h-50zM39 64v202.3l9 9 9-9V169h23v-18H57v-14h23v-18H57v-14h23V87H57V64H39zm306 169v247c0 20 46 20 46 0V233h-46zm103 28c-11.5 0-23 7-23 27v192c0 20 46 20 46 0V288c0-20-11.5-27-23-27zm-343 4v215c0 20 46 20 46 0V265h-46zm160 0v215c0 20 46 20 46 0V265h-46zm-34 5.6l-46 23V480c0 20 46 20 46 0V270.6zm-206 7.1V480c0 20 46 20 46 0V277.7l-23 23-23-23z"/></svg>
```
</details>

<details>
<summary>radio.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M71 32v135h18V32H71zm256 0v135h18V32h-18zm-208 95.604V167h18v-39.396h-18zm256 0V167h18v-39.396h-18zM57 185v99.27l16 16V487h110V300.27l16-16V185H57zm256 0v99.27l16 16V487h110V300.27l16-16V185H313zm-96 7v80h16.432v-80H217zm256 0v80h16.432v-80H473zm-393 7h96v18H80v-18zm256 0h96v18h-96v-18zM80 231h96v18H80v-18zm256 0h96v18h-96v-18zM80 263h96v18H80v-18zm256 0h96v18h-96v-18zm-224 41a24 24 0 0 1 24 24 24 24 0 0 1-24 24 24 24 0 0 1-24-24 24 24 0 0 1 24-24zm256 0a24 24 0 0 1 24 24 24 24 0 0 1-24 24 24 24 0 0 1-24-24 24 24 0 0 1 24-24z"/></svg>
```
</details>

<details>
<summary>medkit.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M76 46c-33.24 0-60 26.76-60 60v300c0 33.24 26.76 60 60 60h360c33.24 0 60-26.76 60-60V106c0-33.24-26.76-60-60-60zm120 60h120v90h90v120h-90v90H196v-90h-90V196h90z"/></svg>
```
</details>

<details>
<summary>firstaid.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M256 73c-62.875 0-91.913 11.948-105.273 26.979-11.632 13.086-13.324 30.848-13.59 51.021h30.437c1.634-13.963 7.309-26.44 19.438-34.518C201.703 106.7 223.253 103 256 103c32.753 0 54.311 3.739 68.996 13.54 12.115 8.084 17.788 20.546 19.426 34.46h30.441c-.266-20.173-1.958-37.935-13.59-51.021C347.913 84.948 318.875 73 256 73zm-135 94v16h62v-16h-62zm208 0v16h62v-16h-62zM81.47 201c-13.866 0-28.232 6.837-38.97 17.412C31.762 228.988 25 243 25 256v192c0 14.5 3.485 23.754 9.37 29.633C40.253 483.51 49.53 487 64.063 487h384.387c14.253 0 23.382-3.463 29.219-9.342C483.507 471.78 487 462.5 487 448V256c0-13-6.777-27.05-17.363-37.637C459.05 207.777 445 201 432 201H81.47zM224 256h64v64h64v64h-64v64h-64v-64h-64v-64h64v-64z"/></svg>
```
</details>

<details>
<summary>cola.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M171 42l-20 48h210l-20-48H171zm-19.45 65.55v296.9h208.9v-296.9h-208.9zM151 422l20 48h170l20-48H151z"/></svg>
```
</details>

<details>
<summary>coffee.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M221.97 54.406c-40.375 0-77.013 8.01-104.345 21.563C90.293 89.52 70.937 109.51 70.937 134c0 2.57.213 5.094.626 7.563l-.032 5.875c-.555 82.898 16.25 164.612 14.97 244.718-.372 23.295 14.294 43.908 38 57.594s56.797 21.5 97.125 21.5c40.357 0 71.338-8.024 92.906-22.03 21.57-14.008 33.408-34.712 33.408-56.908 0-3.17.054-6.345.125-9.53 42.143-1.114 75.316-23.45 97.125-52.563 22.235-29.684 34.027-66.306 34.687-99.626.66-33.32-9.983-66.91-39.156-80.594-14.588-6.842-30.593-6.573-49.25-1.125-6.16 1.798-12.548 4.25-19.126 7.375.07-2.93.125-5.86.125-8.75v-6.72c.33-2.214.5-4.484.5-6.78 0-24.49-19.357-44.478-46.69-58.03-27.33-13.554-63.937-21.564-104.31-21.564zm0 18.688c37.87 0 72.087 7.752 96.03 19.625 23.943 11.87 36.28 26.974 36.28 41.28 0 14.306-12.337 29.44-36.28 41.313-23.943 11.87-58.16 19.593-96.03 19.593-37.87 0-72.09-7.722-96.032-19.594-23.943-11.87-36.313-27.006-36.313-41.312 0-14.306 12.37-29.41 36.313-41.28 23.942-11.874 58.16-19.626 96.03-19.626zm-69.657 39.03c-23.19 6.707-37.907 16.684-37.907 27.814 0 20.193 48.398 36.562 108.094 36.562 59.696 0 108.063-16.37 108.063-36.563 0-10.264-12.52-19.546-32.657-26.187 5.266 4.105 8.22 8.692 8.22 13.563 0 17.186-36.765 31.124-82.126 31.124-45.36 0-82.125-13.938-82.125-31.125 0-5.518 3.788-10.693 10.438-15.187zm263.312 68.282c4.34-.023 7.825.793 10.53 2.063 10.826 5.076 18.406 22.81 17.908 48.124-.5 25.313-9.714 55.51-26.844 78.375-16.296 21.75-38.106 36.352-67.126 37.905 4.352-49.843 14.23-100.49 19.28-147.844 20.724-13.842 35.894-18.567 46.25-18.624z"/></svg>
```
</details>

<details>
<summary>snack_candy.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M296.385 64.965s-17.449 15.537-26.69 12.29c-3.338-1.172-6.104-4.45-8.353-8.49L244.398 85.71l84.582 84.584 60.258-60.258-14.955-14.955c-3.33 1.341-6.57 2.1-9.422 1.842-10.105-.913-23.527-19.315-23.527-19.315S325.559 92.59 316.4 90.602c-10.594-2.3-20.015-25.637-20.015-25.637zm-64.713 33.47l-60.254 60.256L256 243.273l60.254-60.253zm170.293 24.327l-60.258 60.258 84.584 84.582 60.256-60.256zM158.69 171.418l-44.802 44.803 100.488 68.675L243.273 256zm170.29 24.328L268.726 256l84.582 84.582 60.255-60.254zM78.491 213.828L48.848 278.02l85.732.11 48.123 93.856 72.02-17.418 49.988 79.266 29.115-45.504zM256 268.727l-26.504 26.503 100.488 68.676 10.598-10.597zM34.107 296l-8.654 8.654 181.893 181.893 67.047-67.047-28-44.4-73.239 17.712-49.58-96.697L34.777 296z"/></svg>
```
</details>

<details>
<summary>armor_heavy.svg</summary>

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M0 0h512v512H0z"/><path fill="#fff" d="M350.29 21.113l-36.925 85.782 39.828 17.144 36.926-85.782-39.83-17.145zm-188.362.342l-40.115 16.46 35.453 86.4 40.115-16.46-35.452-86.4zm30.898 6.35l-8.133 3.402 28.77 70.133 6.6 16.094-16.08 6.556-40.112 16.46-16.093 6.6-6.6-16.09-28.564-69.59-11.1 4.644a112.952 112.952 0 0 1-18.093 154.4v36.47h93.51v78.048H83.42v14.265h93.51v78.158H83.42v38.338c16.8 16.8 94.695 25.194 172.592 25.194 77.896 0 155.792-8.394 172.592-25.194v-38.338h-93.512V349.21h93.512V334.93h-93.542v-78.147h93.508v-36.46a112.952 112.952 0 0 1-18.093-154.4l-11.34-4.75-30 69.686-6.883 15.986-15.984-6.883-39.774-17.06-15.984-6.883 6.883-15.985 29.683-68.97-7.892-3.26a72.275 72.275 0 0 1-126.36 0zM66 274.182v43.363h93.543v-43.363H66zm286.457 0v43.363H446v-43.363h-93.543zM66 366.605v43.364h93.543v-43.365H66zm286.457 0v43.364H446v-43.365h-93.543z"/></svg>
```
</details>
