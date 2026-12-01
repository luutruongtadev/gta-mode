using System;
using GtaMods.Shared;

// Test kho dạng ô lưới: số ô, xếp món vào ô đã lưu, tách chồng khi kéo, bấm trúng ô.
internal static class GridTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Kho dang luoi (keo tha):");
        check(GridLayout.CellCount(3, -1, 5, 30) == 30, "it do: van co du 30 o (6 hang x 5)");
        check(GridLayout.CellCount(40, -1, 5, 30) == 45, "nhieu do: them hang, luon con o trong");
        check(GridLayout.CellCount(2, 52, 5, 30) == 55, "mon luu o so 52: bang mo rong toi o do");

        int[] a = GridLayout.Assign(new[] { 7, -1, 7, 0 }, 30);
        check(a[0] == 7 && a[3] == 0, "mon co o da luu nam dung o");
        check(a[2] != 7 && a[2] >= 0 && a[1] >= 0 && a[1] != a[2] && a[1] != 0 && a[2] != 0, "trung o / chua co o: vao o trong dau tien, khong de len nhau");
        int[] b = GridLayout.Assign(new[] { -1, -1, -1 }, 30);
        check(b[0] == 0 && b[1] == 1 && b[2] == 2, "chua sap xep: xep lan luot tu o dau");
        int[] c = GridLayout.Assign(new[] { 99 }, 30);
        check(c[0] == 0, "o luu vuot ngoai bang: dua ve o trong");

        check(GridLayout.Amount(10, true, false, false) == 10, "keo binh thuong: ca chong");
        check(GridLayout.Amount(11, true, true, false) == 6, "Shift: mot nua (lam tron len)");
        check(GridLayout.Amount(11, true, false, true) == 1 && GridLayout.Amount(11, true, true, true) == 1, "Ctrl: 1 cai");
        check(GridLayout.Amount(5, false, true, true) == 5, "do khong xep chong: luon ca mon");

        // lưới 5 cột, ô 0.04 x 0.07, khe 0.004 / 0.007, bắt đầu (0.1, 0.2)
        check(GridLayout.HitCell(0.12f, 0.23f, 0.1f, 0.2f, 0.04f, 0.07f, 0.004f, 0.007f, 5, 6, 0) == 0, "bam o dau tien");
        check(GridLayout.HitCell(0.1f + 0.044f * 2 + 0.01f, 0.2f + 0.077f + 0.01f, 0.1f, 0.2f, 0.04f, 0.07f, 0.004f, 0.007f, 5, 6, 0) == 7, "hang 2 cot 3 = o 7");
        check(GridLayout.HitCell(0.12f, 0.23f, 0.1f, 0.2f, 0.04f, 0.07f, 0.004f, 0.007f, 5, 6, 2) == 10, "cuon 2 hang: o tren cung la o 10");
        check(GridLayout.HitCell(0.1f + 0.0415f, 0.23f, 0.1f, 0.2f, 0.04f, 0.07f, 0.004f, 0.007f, 5, 6, 0) == -1, "bam vao khe giua hai o: khong chon");
        check(GridLayout.HitCell(0.05f, 0.23f, 0.1f, 0.2f, 0.04f, 0.07f, 0.004f, 0.007f, 5, 6, 0) == -1 &&
              GridLayout.HitCell(0.1f + 0.044f * 5 + 0.01f, 0.23f, 0.1f, 0.2f, 0.04f, 0.07f, 0.004f, 0.007f, 5, 6, 0) == -1, "ngoai luoi: -1");
    }
}
