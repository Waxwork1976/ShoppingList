export type Translations = Record<string, string> | null | undefined

export interface CatalogDoc {
  id: string
  kind: string
  name: string
  translations?: Translations
  order: number
  _etag?: string | null
}

export interface Category extends CatalogDoc { kind: 'category'; icon?: string | null }
export interface Unit extends CatalogDoc { kind: 'unit'; abbreviation: string; step: number }
export interface Product extends CatalogDoc {
  kind: 'product'
  categoryId: string
  unitId?: string | null
  defaultQuantity: number
  imageUrl?: string | null
  starred: boolean
  archived: boolean
  tracked: boolean
  stock: number
  min: number
  /** EAN/UPC codes on the packaging. */
  barcodes?: string[]
}
export interface BarcodeLookup {
  code: string
  product?: Product | null
  suggestion?: {
    name: string; brand?: string | null; imageUrl?: string | null; source: string
    genericName?: string | null; categories?: string | null
  } | null
}
export interface TemplateLine { productId: string; quantity: number }
export interface Template extends CatalogDoc { kind: 'template'; lines: TemplateLine[] }

export interface Catalog { categories: Category[]; products: Product[]; units: Unit[]; templates: Template[] }

export interface EditLock { userId: string; userName: string; expiresAt: string }
export interface ListNotice { from: string; message: string; at: string }
export interface ShoppingList {
  id: string; listId: string; name: string; createdAt: string; updatedAt: string
  archived?: boolean; lock?: EditLock | null; notice?: ListNotice | null; _etag?: string | null
  /** Rayon ids in this shop's walk order; empty = default rayon order. */
  aisleOrder?: string[] | null
}
export interface ListItem {
  id: string; listId: string; productId: string; quantity: number; note?: string | null
  done: boolean; missing: boolean; updatedAt: string
}
export interface ListView { list: ShoppingList; items: ListItem[] }

export interface HouseholdMember { email: string; name: string; role: 'prepare' | 'shop' | 'both' | string }
export interface PromoSource { storeUrl?: string | null; storeName?: string | null; lastReadAt?: string | null; status: string; error?: string | null }
export interface AppSettings {
  id: string; locale: string; currency: string; defaultListId?: string | null
  household: HouseholdMember[]; promo: PromoSource; theme: Record<string, string>; restockFactor: number; _etag?: string | null
}
export interface Me { id: string; email: string; name: string }
export interface Bootstrap { me: Me; settings: AppSettings; catalog: Catalog; lists: ShoppingList[] }

export interface PromoDeal {
  name: string; deal: string; price?: string | null; oldPrice?: string | null; until?: string | null
  matchedProduct?: string | null; productId?: string | null
}
export interface RankedDeal { deal: PromoDeal; reasons: string[]; score: number }
export interface PromoView { source: PromoSource; readAt?: string | null; deals: RankedDeal[] }

export interface FinishResult { bought: number; missing: number; stockUpdated: number; view: ListView }

export interface ClientConfig { apiBaseUrl: string; clientId: string; authority: string; scopes: string[]; redirectUri?: string }

export interface ApiErrorBody { error: string; message?: string; details?: { lock?: EditLock } }
