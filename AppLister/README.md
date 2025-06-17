# Dosya Sıkıştırma Uygulaması

Bu proje, Visual Studio 2022 kullanılarak .NET 8 ve WPF teknolojileriyle geliştirilmiş modern bir dosya sıkıştırma ve açma uygulamasıdır. 
Uygulama hem klasik ZIP formatını hem de LZMA, LZMA2 gibi yüksek oranlı sıkıştırma algoritmalarını destekler. 
Ayrıca geliştiriciye özgü özel bir `.yek` uzantılı arşiv formatı ve özel header imzalama sistemi ile birlikte gelir.

## Özellikler

- **Dosya/Klasör Sıkıştırma**  
  - ZIP, LZMA, LZMA2 formatlarında sıkıştırma desteği  
  - Özel `.yek` arşiv formatı ve imza doğrulaması

-  **Dosya/Klasör Açma (Extract)**  
  - Yek arşivleri ve yaygın formatları hızlıca açma

-  **Şifreleme Desteği**  
  - Sıkıştırılmış arşivlere AES temelli parola koruması

-  **Kullanıcı Dostu Arayüz**  
  - WPF tabanlı sade ve sezgisel kullanıcı arayüzü

##  Kullanım Senaryoları

- Yüksek sıkıştırma oranı isteyen kullanıcılar için LZMA/LZMA2
- Özel arşiv formatı ile veri bütünlüğünü imza ile sağlama
- Dosyaları şifreleyerek yerel güvenlik sağlama


## Geliştirici

**Yunus Emre Küçükbaş**  

## Teknolojiler

- .NET 8 (C#)
- WPF (Windows Presentation Foundation)
- 7-Zip SDK (LZMA/LZMA2)
- AES Şifreleme Kütüphanesi
- Özel `YEK` Arşiv Formatı
