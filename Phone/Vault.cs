// SPDX-License-Identifier: GPL-3.0
using System;
using System.IO;
using System.Security.Cryptography;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using System.Linq;
using RandomNumberGenerator=System.Security.Cryptography.RandomNumberGenerator;

enum DataProtectionScope { CurrentUser }
static class ProtectedData {
    const string Alias="wpy.mobile.data.v1";
    static readonly Lazy<byte[]> Key=new(LoadKey);
    static byte[] LoadKey(){
        using var store=KeyStore.GetInstance("AndroidKeyStore");
        store.Load(null);
        string file=Path.Combine(Android.App.Application.Context.NoBackupFilesDir.AbsolutePath,"local.key");
        if(!store.ContainsAlias(Alias)){
            if(File.Exists(file))throw new CryptographicException();
            using var gen=KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes,"AndroidKeyStore");
            using var spec=new KeyGenParameterSpec.Builder(Alias,KeyStorePurpose.Encrypt|KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm).SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone).SetKeySize(256).Build();
            gen.Init(spec);gen.GenerateKey().Dispose();
        }
        using var key=store.GetKey(Alias,null);
        using var cipher=Cipher.GetInstance("AES/GCM/NoPadding");
        if(File.Exists(file)){
            var enc=File.ReadAllBytes(file);
            using var parameters=new GCMParameterSpec(128,enc.Take(12).ToArray());
            cipher.Init(Javax.Crypto.CipherMode.DecryptMode,key,parameters);
            return cipher.DoFinal(enc,12,enc.Length-12);
        }
        cipher.Init(Javax.Crypto.CipherMode.EncryptMode,key);
        byte[] material=RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(file+".tmp",cipher.GetIV().Concat(cipher.DoFinal(material)).ToArray());
        File.Move(file+".tmp",file);
        return material;
    }
    public static byte[] Protect(byte[] plain,byte[] purpose,DataProtectionScope scope){
        using var aes=new AesGcm(Key.Value,16);
        var buffer=new byte[28+plain.Length];
        RandomNumberGenerator.Fill(buffer.AsSpan(0,12));
        aes.Encrypt(buffer.AsSpan(0,12),plain,buffer.AsSpan(28),buffer.AsSpan(12,16),purpose);
        return buffer;
    }
    public static byte[] Unprotect(byte[] buffer,byte[] purpose,DataProtectionScope scope){
        using var aes=new AesGcm(Key.Value,16);
        var plain=new byte[buffer.Length-28];
        aes.Decrypt(buffer.AsSpan(0,12),buffer.AsSpan(28),buffer.AsSpan(12,16),plain,purpose);
        return plain;
    }
}

