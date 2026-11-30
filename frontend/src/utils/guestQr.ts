import { jsPDF } from "jspdf";
import QRCode from "qrcode";
import { GuestDto } from "../types";

export const guestPublicUrl = (publicId: string) => `${window.location.origin}/guest/${publicId}`;

export const guestQrDataUrl = (guest: Pick<GuestDto, "publicId">) => QRCode.toDataURL(guestPublicUrl(guest.publicId), {
  width: 420,
  margin: 1,
  errorCorrectionLevel: "M",
});

export const downloadGuestQrPdf = async (guest: GuestDto) => {
  const pdf = new jsPDF({ unit: "mm", format: "a4" });
  const qr = await guestQrDataUrl(guest);
  const canvas = document.createElement("canvas");
  canvas.width = 1700; canvas.height = 1050;
  const context = canvas.getContext("2d")!;
  context.fillStyle = "#ffffff"; context.fillRect(0, 0, canvas.width, canvas.height);
  context.fillStyle = "#18233b"; context.font = "bold 56px Arial, sans-serif"; context.fillText("Карточка гостя", 80, 110);
  context.font = "36px Arial, sans-serif";
  const lines = [
    `ФИО: ${guest.name}`,
    `Email: ${guest.email || "—"}`,
    `Телефон: ${guest.phone || "—"}`,
    `Группа: ${guest.groupName || "—"}`,
    `Категория: ${guest.categoryName || "—"}`,
    `Статус: ${guest.status}`,
  ];
  lines.forEach((line, index) => context.fillText(line, 80, 200 + index * 70));
  pdf.addImage(canvas.toDataURL("image/png"), "PNG", 10, 10, 190, 117);
  pdf.addImage(qr, "PNG", 68, 135, 75, 75);
  pdf.save(`guest-${guest.id}-qr.pdf`);
};
