@echo off
cd /d "C:\Users\Franco\Desktop\CalypsoMobile\CalypsoMobile.Android"
echo Se compileaza si se semneaza APK-ul pentru Android...
dotnet publish -c Release -f net10.0-android -r android-arm64 -p:AndroidPackageFormat=apk --force
echo.
echo GATA! Se deschide folderul cu APK-ul semnat...
explorer "bin\Release\net10.0-android\android-arm64\publish"
copy /Y "C:\Users\Franco\Desktop\CalypsoMobile\CalypsoMobile.Android\bin\Release\net10.0-android\android-arm64\publish\com.calypso.mobile-Signed.apk" "\\192.168.4.248\GEST\SAMW\Install CalypsoMobileServer\AndroidApp\CalypsoMobile.apk"
pause
