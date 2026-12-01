import { CommercialTermsDto } from '../../quotation-requests/dtos/quotation-request.dto';

/**
 * deadline: o prazo terminou; superseded: o comprador enviou uma solicitação mais recente;
 * ordered: o comprador já fez o pedido de compra com este fornecedor.
 */
export type PublicQuotationClosedReason = 'deadline' | 'superseded' | 'ordered';

export interface PublicQuotationItemDto {
  readonly id: string;
  readonly name: string;
  readonly quantity: number;
  readonly unit: string;
  /** Preço que este fornecedor já informou; `null` se ainda não cotou o item. */
  readonly unitPrice: number | null;
}

/** O que o fornecedor vê pelo link público: só a cotação dele. */
export interface PublicSupplierQuotationDto {
  readonly code: string;
  readonly buyerName: string;
  readonly supplierName: string;
  readonly subject: string;
  readonly responseDeadline: string | null;
  readonly deliveryAddress: string | null;
  readonly instructions: string | null;
  /** `false` depois do prazo ou quando a cotação foi encerrada: a resposta fica só para leitura. */
  readonly canRespond: boolean;
  /** Por que a cotação não aceita mais respostas; `null` enquanto aceita. */
  readonly closedReason: PublicQuotationClosedReason | null;
  readonly respondedAtUtc: string | null;
  readonly terms: CommercialTermsDto | null;
  readonly items: readonly PublicQuotationItemDto[];
}

export interface SubmitSupplierQuotationDto {
  readonly prices: readonly { readonly itemId: string; readonly unitPrice: number }[];
  readonly deliveryDays: number | null;
  readonly paymentTerms: string | null;
  readonly freightCost: number | null;
  readonly minimumOrderValue: number | null;
  readonly proposalValidUntil: string | null;
  readonly notes: string | null;
}
